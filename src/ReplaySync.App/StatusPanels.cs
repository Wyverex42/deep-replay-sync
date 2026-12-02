namespace DeepReplaySync;

enum Level { Idle, Good, Warning, Danger }

/// <summary>
/// One app's panel: its colour, one status line and an optional hint line (what the screen reading lacks, or what
/// to do). The order of the checks matters: the first one which applies wins, so everything which means "not
/// working" or "not guarded" comes before anything reassuring.
/// </summary>
readonly record struct Panel(Level Level, string Status, string? Hint = null)
{
    // A worst case below this is within what the clocks can resolve
    const double ClearlyAhead = 2;
    // A short stall is normal for Deepdom (15 s freezes were seen), a long one is not
    const double LongUnresponsive = 3;
    // The normal holds at x1 are shorter than this
    const double LongHold = 10;

    /// <summary>What the window knows beyond the snapshot.</summary>
    public readonly record struct View(bool CleanStarting, double ActivitySeconds, double GreenLag);

    public static Panel Dom(SyncSnapshot s, View v)
    {
        var dom = s.Dom;
        if (v.CleanStarting) return Starting(s, v, dom.Label);
        if (Common(dom, "Deepdom") is { } common) return common;
        var r = dom.Reading!.Value;
        bool fast = r.Speed > 1;

        if (s.DomLoading) return new(Level.Danger, "Reset or loading", "Press Set in its Replay Manage window, or use Setup");
        if (s.DomChartStuck)
            return new(Level.Danger, "Chart not moving", "Its replay plays on, but the chart stands still (frozen or scrolled back)");
        if (s.SpeedTarget is { } target)
        {
            return s.Overtaking
                ? new(Level.Warning, $"Playing x{r.Speed} until it has passed Deepchart")
                : new(Level.Warning, $"Changing speed to x{target}");
        }
        if (s.DomUnconfirmed) return new(Level.Warning, "Time changed", "Confirmed at its next minute change");

        Panel panel;
        if (!r.Playing) panel = s.SyncOn ? new(Level.Warning, "Paused: Deepchart waits") : new(Level.Idle, "Paused");
        else if (!s.SyncOn) panel = new(Level.Warning, $"Playing x{r.Speed} on its own", "Play syncs both");
        else panel = new(Level.Good, fast ? $"Fast forward x{r.Speed}" : $"Playing x{r.Speed}");

        // The seconds matter while it plays: without them Deepchart lags up to a minute
        if (r.Playing && s.DomHint is { } hint) panel = Worse(panel, Level.Warning) with { Hint = hint };
        return panel;
    }

    public static Panel Chart(SyncSnapshot s, View v)
    {
        var chart = s.Chart;
        if (v.CleanStarting) return Starting(s, v, chart.Label);
        if (Common(chart, "Deepchart", "It can not be paused until it answers") is { } common) return common;
        var r = chart.Reading!.Value;
        bool playing = r.Playing;

        // Before anything about times: those of a reset Deepchart mean nothing
        if (s.ChartReset) return new(Level.Danger, "Reset", "Press Set in its Replay Manage window, or use Setup");

        // In fast forward a little ahead is accepted
        if (s is { Ahead: > 0, AheadBound: > ClearlyAhead, FastForward: false })
        {
            return new(Level.Danger, "Ahead of Deepdom",
                playing ? "Playing past what Deepdom has played" : "Don't read the chart until Deepdom has passed it");
        }

        if (!s.SyncOn)
            return playing ? new(Level.Danger, "Playing on its own, not synced", "Play syncs both") : new(Level.Idle, "Paused");

        if (s.SpeedTarget is { } target)
        {
            return s.Overtaking
                ? new(Level.Warning, "Slowing to x1: waits for Deepdom to pass")
                : new(Level.Warning, $"Changing speed to x{target}");
        }
        if (s.Activity is { } activity) return new(Level.Warning, $"{activity} ({v.ActivitySeconds:0} s)");

        Panel panel = s.FastForward ? FastForward(s, playing) : AtOneX(s, v, playing);
        if (s.SpeedTarget is null && !s.ChartBoost && s.Dom.Reading is { } d && d.Speed != r.Speed)
            panel = Worse(panel, Level.Warning) with { Hint = $"Speeds differ: Deepchart x{r.Speed}, Deepdom x{d.Speed}" };
        else if (panel.Hint is null && s.ChartHint is { } hint)
            panel = Worse(panel, Level.Warning) with { Hint = hint };
        return panel;
    }

    static Panel FastForward(SyncSnapshot s, bool playing)
    {
        string gap = s.FastAhead is null ? ", gap not measured yet" : "";
        return playing
            ? new(Level.Good, $"Fast forward{gap}", "Slow to x1 before trading")
            : new(Level.Warning, $"Fast forward: waits for Deepdom{gap}");
    }

    static Panel AtOneX(SyncSnapshot s, View v, bool playing)
    {
        string doing = playing ? "Following" : "Held";
        if (s.ChartBoost && playing)
        {
            return new(Level.Warning, $"Catching up at x{s.Chart.Reading?.Speed}");
        }

        // Deepdom's own panel says why it is paused
        if (!playing && s.HoldKey == "dom-paused") return new(Level.Warning, "Waits: Deepdom is paused");

        if (!playing && s.HeldFor is double held && held > LongHold)
            return new(Level.Warning, $"Held {held:0} s", ShortHoldReason(s.HoldKey));

        if (s.Ahead is not { } ahead)
            return new(Level.Warning, $"{doing}, gap not known yet", ShortHoldReason(s.HoldKey));
        if (ahead > 0)
            return new(Level.Warning, "May be ahead");

        double lag = -ahead;
        return new(lag > v.GreenLag ? Level.Warning : Level.Good, doing);
    }

    static string? ShortHoldReason(string? key) => key switch
    {
        null => null,
        "dom-stuck" => "Deepdom's chart is not moving",
        "dom-unconfirmed" => "Deepdom's time is confirmed at its next minute change",
        "chart-minute" => "Its time can not be read",
        "dom-minute" => "Deepdom's time can not be read",
        "chart-gone" => "Its Replay Manage window is not connected",
        "chart-reset" => "It is reset or loading",
        "forward" => "It was Forwarded to Deepdom's minute",
        "play-failed" => "It did not take Play",
        _ when key.StartsWith("bound:minute", StringComparison.Ordinal) => "Deepdom's seconds are not known",
        _ when key.StartsWith("bound:", StringComparison.Ordinal) => "Deepdom has not certainly passed it",
        _ => null,
    };

    /// <summary>Not found, not responding, nothing read yet, date unreadable: the same for both apps.</summary>
    static Panel? Common(AppSnapshot app, string name, string? unresponsiveHint = null)
    {
        if (!app.Connected)
        {
            return new(Level.Danger, "Replay Manage window not found",
                $"Open it. If {name} runs as administrator, so must this app");
        }
        if (!app.Responding)
        {
            return new(app.UnresponsiveFor > LongUnresponsive ? Level.Danger : Level.Warning,
                $"Not responding ({app.UnresponsiveFor:0} s)", unresponsiveHint);
        }
        if (app.Reading is not { } r) return new(Level.Idle, "Connected, reading");
        if (r.Minute is null) return new(Level.Danger, $"Can't read its date \"{r.Text}\"");
        return null;
    }

    /// <summary>During a clean start each step names its app; a step for both shows in both panels.</summary>
    static Panel Starting(SyncSnapshot s, View v, string label)
    {
        const string Prefix = "Clean start: ";
        if (s.Activity is not { } activity) return new(Level.Warning, "Starting");
        string step = activity.StartsWith(Prefix, StringComparison.Ordinal) ? activity[Prefix.Length..] : activity;
        string other = label == "Deepdom" ? "Deepchart" : "Deepdom";
        bool mine = step.Contains(label, StringComparison.Ordinal) || !step.Contains(other, StringComparison.Ordinal);
        if (!mine) return new(Level.Warning, "Starting", $"Waits for {other}");

        // "waiting for Deepchart to load, this can take minutes": the step, and what follows it as the hint
        int comma = step.IndexOf(", ", StringComparison.Ordinal);
        string? more = comma < 0 ? null : Capitalized(step[(comma + 2)..]);
        if (comma >= 0) step = step[..comma];
        return new(Level.Warning, $"{Capitalized(step)} ({v.ActivitySeconds:0} s)", more);
    }

    /// <summary>
    /// Deepchart's gap to Deepdom for the header, empty while not known. At x1 the best guess, or the worst case
    /// while that says it may be ahead. In fast forward the rough gap.
    /// </summary>
    public static string Lag(SyncSnapshot s)
    {
        if (!s.Chart.Connected || !s.Dom.Connected || s.ChartReset) return "";
        if (s.FastForward)
            return s.FastAhead is not { } f ? "" : f > 0 ? $"~{f:0} s ahead" : $"~{-f:0} s behind";
        if (s is { Ahead: >= 0, AheadBound: > 0 }) return $"up to {s.AheadBound:0.0} s ahead";
        return s.Ahead is not { } a ? "" : a > 0 ? $"{a:0.0} s ahead" : $"{-a:0.0} s behind";
    }

    static string Capitalized(string text) => text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];

    static Panel Worse(Panel p, Level level) => p.Level >= level ? p : p with { Level = level };

    /// <summary>The time in the header: Deepdom's earliest, Deepchart's latest, or ??-seconds until anchored.</summary>
    public static string Time(AppSnapshot app) =>
        app.DisplayedMinute is not { } minute ? "—"
        : app.Anchored ? $"{app.Estimate:HH:mm:ss}"
        : $"{minute:HH:mm}:??";
}
