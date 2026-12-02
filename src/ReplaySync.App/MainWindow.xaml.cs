using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace DeepReplaySync;

/// <summary>Shows the runner's latest status and posts commands to it. It never calls UI Automation itself.</summary>
public partial class MainWindow : Window
{
    const int MaxLogChars = 40_000;
    const string None = "—";
    // Segoe MDL2 Assets
    const string PlayIcon = "", PauseIcon = "", StopIcon = "", Down = "", Up = "";
    static readonly TimeSpan StaleAfter = TimeSpan.FromSeconds(6);
    // Longer than the runner's own limit, as a command may have to end first
    static readonly TimeSpan CloseTimeout = TimeSpan.FromSeconds(60);
    static readonly TimeSpan MessageFor = TimeSpan.FromSeconds(8);
    // The first tab: Replay once both replays are seen loaded within this time, otherwise Setup
    const double ChooseTabAfter = 1, ChooseTabUntil = 4;

    readonly Settings _settings = Settings.Load();
    readonly SyncRunner _runner;
    readonly DispatcherTimer _refresh;
    readonly long _openedAt = Stopwatch.GetTimestamp();

    long? _requestedAt;
    long? _speedRequestedAt;
    long _messageAt;
    string? _lastLogLine;
    bool _offersPause;
    bool _tabChosen;
    bool _closing, _closed;

    public MainWindow()
    {
        InitializeComponent();
        FillSettings(_settings);
        TopmostBox.IsChecked = Topmost = _settings.AlwaysOnTop;
        PlayPauseButton.Content = PlayIcon;

        _runner = new SyncRunner(_settings.ToOptions());
        _refresh = new DispatcherTimer(TimeSpan.FromMilliseconds(250), DispatcherPriority.Normal, (_, _) => UpdateDisplay(), Dispatcher);
        _refresh.Start();
    }

    internal void ShowUiError(string message) => ShowMessage($"Display error: {message}");

    void ShowMessage(string text)
    {
        MessageText.Text = text;
        MessageText.Visibility = Visibility.Visible;
        _messageAt = Stopwatch.GetTimestamp();
    }

    // Display

    void UpdateDisplay()
    {
        DrainLog();
        if (_closing) return;
        if (MessageText.Visibility == Visibility.Visible && Stopwatch.GetElapsedTime(_messageAt) > MessageFor)
            MessageText.Visibility = Visibility.Collapsed;

        if (_runner.Fatal is { } fatal)
        {
            var stopped = new Panel(Level.Danger, "The sync stopped", "Pause Deepchart by hand and restart this app");
            ShowPanel(DomBox, DomStatus, DomHint, stopped);
            ShowPanel(ChartBox, ChartStatus, ChartHint, stopped);
            DomTime.Text = ChartTime.Text = None;
            ChartLag.Text = "";
            DetailsText.Text = fatal;
            PlayPauseButton.IsEnabled = StartButton.IsEnabled = false;
            return;
        }
        if (_runner.Latest is not { } status) return;

        var s = status.Sync;
        bool starting = _runner.CleanStarting;
        bool working = s.Activity is not null;
        bool stale = !working && Stopwatch.GetElapsedTime(status.PublishedAt) > StaleAfter;
        ChooseFirstTab(s);

        var view = new Panel.View(starting, Stopwatch.GetElapsedTime(status.ActivitySince).TotalSeconds, _settings.GreenLag);
        var notUpdating = new Panel(Level.Danger, "Not updating", "A window is not answering. Pause Deepchart by hand if in doubt");
        ShowPanel(DomBox, DomStatus, DomHint, stale ? notUpdating : Panel.Dom(s, view));
        ShowPanel(ChartBox, ChartStatus, ChartHint, stale ? notUpdating : Panel.Chart(s, view));
        ShowTime(DomTime, s.Dom, starting || stale);
        // The times of a reset Deepchart mean nothing
        ShowTime(ChartTime, s.Chart, starting || stale || s.ChartReset);
        ChartLag.Text = starting || stale ? "" : Panel.Lag(s);

        UpdatePlayPause(status, working);
        UpdateSpeedButtons(status, working);
        StartButton.IsEnabled = !starting && !working && s.Chart.Connected && s.Dom.Connected;
        StartButton.ToolTip = StartButton.IsEnabled ? null : "Both Replay Manage windows must be open";
        if (DetailsPanel.Visibility == Visibility.Visible) DetailsText.Text = Details(s);
    }

    void ShowPanel(Border box, TextBlock status, TextBlock hint, Panel panel)
    {
        box.Background = Brush(panel.Level switch
        {
            Level.Good => "GoodBack",
            Level.Warning => "WarningBack",
            Level.Danger => "DangerBack",
            _ => "IdleBack",
        });
        status.Text = panel.Status;
        hint.Text = panel.Hint ?? "";
    }

    void ShowTime(TextBlock time, AppSnapshot app, bool unknown)
    {
        time.Text = unknown ? None : Panel.Time(app);
        time.Foreground = Brush(app.Connected && app.Responding ? "Text" : "Muted");
    }

    /// <summary>Everything the panels leave out, for finding out why the sync does what it does.</summary>
    static string Details(SyncSnapshot s)
    {
        var text = new StringBuilder();
        string gap = s.Ahead is not { } a ? "not known" : a > 0 ? $"{a:0.0} s ahead" : $"{-a:0.0} s behind";
        string worst = s.AheadBound is not { } b ? "not known" : b > 0 ? $"up to {b:0.0} s ahead" : $"still {-b:0.0} s behind";
        text.AppendLine($"Gap: {gap}, worst case {worst}");
        if (s.FastForward) text.AppendLine($"Fast forward: kept within about {s.FastBand / 2:0} s");
        if (s.HoldReason is { } hold) text.AppendLine($"Held {s.HeldFor ?? 0:0} s: {hold}");
        text.AppendLine(App(s.Dom, s.DomMinuteOnly ?? "seconds from its time axis") + $", {s.DomAxis}");
        text.AppendLine(App(s.Chart, s.ChartSource));

        string closest = s.WorstAhead is not { } w ? ""
            : s.Violations > 0 ? $", ahead at {s.Violations} of Deepdom's minute changes (worst {w:0.0} s)"
            : $", never ahead at a minute change (closest {-w:0.0} s)";
        text.Append($"{s.Pauses} pauses, held {s.HeldSeconds:0} s{closest}");
        return text.ToString();

        static string App(AppSnapshot app, string source) =>
            app.Reading is not { } r ? $"{app.Label}: no reading"
            : $"{app.Label}: {(r.Playing ? "playing" : "paused")} x{r.Speed}, box \"{r.Text.Trim()}\", "
              + $"{(app.Anchored ? "anchored" : "not anchored")}, rate {app.Rate:0.00} {(app.RateMeasured ? "measured" : "assumed")}, {source}";
    }

    /// <summary>Replay when both apps are already in replay mode at launch, otherwise Setup. Once only.</summary>
    void ChooseFirstTab(SyncSnapshot s)
    {
        if (_tabChosen) return;
        double since = Stopwatch.GetElapsedTime(_openedAt).TotalSeconds;
        bool loaded = s is { ChartReset: false, DomLoading: false }
                      && s.Chart is { Connected: true, Reading.Minute: not null }
                      && s.Dom is { Connected: true, Reading.Minute: not null };
        if (loaded && since >= ChooseTabAfter) _tabChosen = true;
        else if (since >= ChooseTabUntil)
        {
            _tabChosen = true;
            SetupTab.IsChecked = true;
        }
    }

    Brush Brush(string key) => (Brush)FindResource(key);
    static Visibility Show(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;

    // Space is a habit in replay software: a clicked button must not keep the focus and fire again on Space
    void DropFocus()
    {
        // Both calls activate the window, which would steal the focus when pressed from another program
        if (!IsActive) return;
        FocusManager.SetFocusedElement(this, this);
        Keyboard.Focus(this);
    }

    void OnTabChanged(object sender, RoutedEventArgs e)
    {
        // Before InitializeComponent has made the panels
        if (ReplayPanel is null) return;
        if (IsLoaded) _tabChosen = true; // the user's choice wins

        ReplayPanel.Visibility = Show(ReplayTab.IsChecked == true);
        SetupPanel.Visibility = Show(SetupTab.IsChecked == true);
        SettingsPanel.Visibility = Show(SettingsTab.IsChecked == true);
        LogPanel.Visibility = Show(LogTab.IsChecked == true);
        // Scrolling has no effect while collapsed, so once it is laid out
        if (LogTab.IsChecked == true) Dispatcher.BeginInvoke(LogBox.ScrollToEnd, DispatcherPriority.Loaded);

        if (SetupTab.IsChecked == true && StartDate.Text.Length == 0
            && _runner?.Latest?.Sync.Dom.Reading is { Minute: not null } reading)
        {
            StartDate.Text = reading.Text.Trim();
        }
        DropFocus();
    }

    void OnDetailsChanged(object sender, RoutedEventArgs e)
    {
        bool open = DetailsToggle.IsChecked == true;
        DetailsPanel.Visibility = Show(open);
        DetailsToggle.Content = open ? Up : Down;
        if (open && _runner.Latest is { } status) DetailsText.Text = Details(status.Sync);
        DropFocus();
    }

    // Play and Pause, or Cancel during a clean start

    void UpdatePlayPause(SyncRunner.Status status, bool working)
    {
        var s = status.Sync;
        if (_runner.CleanStarting)
        {
            PlayPauseButton.IsEnabled = true;
            SetPlayPause(StopIcon, "Cancel the start", "Raised");
            return;
        }
        // Pause whenever something runs in sync or that can not be told, so pausing is always one click
        _offersPause = s.SyncOn && (!s.Dom.Connected || !s.Dom.Responding || s.Dom.Reading is { Playing: true }
                                    || s.Chart.Reading is { Playing: true });
        // A command is pending until a newer status arrives: a second click must not undo the first
        if (_requestedAt is { } requested && status.PublishedAt > requested) _requestedAt = null;
        PlayPauseButton.IsEnabled = !working && _requestedAt is null
                                    && (_offersPause || (s.Chart.Connected && s.Dom.Connected));
        SetPlayPause(_offersPause ? PauseIcon : PlayIcon, _offersPause ? "Pause both" : "Play both in sync",
            _offersPause ? "Raised" : "Accent");
    }

    void SetPlayPause(string icon, string name, string background)
    {
        PlayPauseButton.Content = icon;
        PlayPauseButton.ToolTip = name;
        System.Windows.Automation.AutomationProperties.SetName(PlayPauseButton, name);
        PlayPauseButton.Background = Brush(background);
    }

    void OnPlayPauseClick(object sender, RoutedEventArgs e)
    {
        DropFocus();
        if (_runner.CleanStarting)
        {
            _runner.CancelCleanStart();
            return;
        }
        PlayPauseButton.IsEnabled = false;
        _requestedAt = Stopwatch.GetTimestamp();
        // What the button said when it was clicked
        if (_offersPause) _runner.Pause();
        else _runner.Play();
    }

    // Speed

    void UpdateSpeedButtons(SyncRunner.Status status, bool working)
    {
        var s = status.Sync;
        if (_speedRequestedAt is { } requested && status.PublishedAt > requested) _speedRequestedAt = null;
        bool enabled = !working && !_runner.CleanStarting && _speedRequestedAt is null && s.SpeedTarget is null
                       && s.Chart.Reading is not null && s.Dom.Reading is not null;
        int? current = s.Dom.Reading?.Speed;
        foreach (var button in SpeedButtons)
        {
            button.IsEnabled = enabled;
            if (int.Parse((string)button.Tag, CultureInfo.InvariantCulture) == (s.SpeedTarget ?? current))
                button.Background = Brush("Accent");
            else
                button.ClearValue(BackgroundProperty);
        }
        SpeedBox.IsEnabled = enabled;
    }

    Button[] SpeedButtons => [Speed1, Speed8, Speed40, Speed100];

    void OnSpeedClick(object sender, RoutedEventArgs e)
    {
        DropFocus();
        RequestSpeed(int.Parse((string)((Button)sender).Tag, CultureInfo.InvariantCulture));
    }

    void OnSpeedBoxKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        e.Handled = true;
        if (!int.TryParse(SpeedBox.Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int speed)
            || speed < 1 || speed > SyncController.MaxSpeed)
        {
            ShowMessage($"Speed: a whole number from 1 to {SyncController.MaxSpeed}.");
            return;
        }
        DropFocus();
        RequestSpeed(speed);
    }

    void RequestSpeed(int speed)
    {
        foreach (var button in SpeedButtons) button.IsEnabled = false;
        SpeedBox.IsEnabled = false;
        _speedRequestedAt = Stopwatch.GetTimestamp();
        _runner.SetSpeed(speed);
    }

    // Clean start

    // A full date only: a bare "10:15" would parse as today
    [GeneratedRegex(@"^[0-9]{2}/[0-9]{2}/[0-9]{4} [0-9]{2}:[0-9]{2}\z")]
    private static partial Regex FullDate();

    void OnStartDateChanged(object sender, RoutedEventArgs e) => StartError.Text = "";

    void OnStartDateKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || !StartButton.IsEnabled) return;
        e.Handled = true;
        OnStartClick(sender, e);
    }

    void OnStartClick(object sender, RoutedEventArgs e)
    {
        DropFocus();
        string text = StartDate.Text.Trim();
        if (!FullDate().IsMatch(text) || ReplayApp.ParseMinute(text) is null)
        {
            StartError.Text = "Enter a full, valid date and time, like 06/01/2026 10:15.";
            return;
        }
        // The panels show how it goes
        ReplayTab.IsChecked = true;
        PlayPauseButton.IsEnabled = false;
        _runner.CleanStart(text);
    }

    // Settings

    void FillSettings(Settings s)
    {
        MarginBox.Text = s.Margin.ToString(CultureInfo.InvariantCulture);
        HysteresisBox.Text = s.Hysteresis.ToString(CultureInfo.InvariantCulture);
        CatchUpBox.Text = s.CatchUp.ToString(CultureInfo.InvariantCulture);
        GreenLagBox.Text = s.GreenLag.ToString(CultureInfo.InvariantCulture);
    }

    void OnDefaultSettingsClick(object sender, RoutedEventArgs e)
    {
        FillSettings(new Settings());
        SettingsMessage.Text = "Defaults filled in. Press Apply to use them.";
        DropFocus();
    }

    void OnApplySettingsClick(object sender, RoutedEventArgs e)
    {
        DropFocus();
        static double Parse(string text) =>
            double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : double.NaN;

        double margin = Parse(MarginBox.Text), hysteresis = Parse(HysteresisBox.Text);
        double catchUp = Parse(CatchUpBox.Text), greenLag = Parse(GreenLagBox.Text);

        string? error = !Settings.ValidMargin(margin) ? "Pause closer than: 0.5 to 60 seconds."
            : !Settings.ValidHysteresis(hysteresis) ? "Resume after a further: 0 to 60 seconds."
            : !Settings.ValidCatchUp(catchUp) ? "Forward when behind by: 30 to 86400 seconds."
            : !Settings.ValidGreenLag(greenLag) ? "Green while behind by up to: 1 to 300 seconds."
            : null;
        if (error is not null)
        {
            SettingsMessage.Text = $"Not applied. {error}";
            return;
        }

        (_settings.Margin, _settings.Hysteresis, _settings.CatchUp, _settings.GreenLag) = (margin, hysteresis, catchUp, greenLag);
        _runner.ApplyTuning(_settings);
        SettingsMessage.Text = _settings.Save() is { } failed ? $"Applied, but not saved: {failed}" : "Applied and saved.";
    }

    void OnTopmostClick(object sender, RoutedEventArgs e)
    {
        Topmost = _settings.AlwaysOnTop = TopmostBox.IsChecked == true;
        if (_settings.Save() is { } failed) SettingsMessage.Text = $"Not saved: {failed}";
        DropFocus();
    }

    // Log

    void DrainLog()
    {
        bool added = false;
        while (_runner.TryTakeLog(out var line))
        {
            LogBox.AppendText(line + Environment.NewLine);
            _lastLogLine = line;
            added = true;
        }
        if (!added) return;
        if (LogBox.Text.Length > MaxLogChars) LogBox.Text = LogBox.Text[^(MaxLogChars / 2)..];
        LogBox.ScrollToEnd();
        LogTab.ToolTip = _lastLogLine;
    }

    // Window

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        const int UseImmersiveDarkMode = 20;
        int on = 1;
        _ = DwmSetWindowAttribute(new WindowInteropHelper(this).Handle, UseImmersiveDarkMode, ref on, sizeof(int));
    }

    protected override async void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (_closed) return;
        // The sync thread first pauses both. Waiting for it here would block the UI thread, so close afterwards.
        e.Cancel = true;
        if (_closing) return;
        _closing = true;
        var closing = new Panel(Level.Warning, "Closing: pausing", "Waits if it is not responding");
        ShowPanel(DomBox, DomStatus, DomHint, closing);
        ShowPanel(ChartBox, ChartStatus, ChartHint, closing);
        ChartLag.Text = "";
        IsEnabled = false;

        var stopped = _runner.StopAsync();
        string[] notPaused = await Task.WhenAny(stopped, Task.Delay(CloseTimeout)) == stopped
            ? await stopped
            : SyncController.AppLabels;
        if (notPaused.Length > 0)
            MessageBox.Show(this, $"Could not pause {string.Join(" and ", notPaused)}. Pause by hand: nothing syncs them now.", Title);

        _refresh.Stop();
        _closed = true;
        // Not from inside OnClosing
        _ = Dispatcher.BeginInvoke(Close);
    }
}
