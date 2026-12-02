// The rules for when a time read from pixels may be trusted. No pixels and no Windows in here.

/// <summary>
/// Deepdom's lower bound from the right-most axis label.
///
/// The label sits at a fixed position a little left of "now" and advances in seconds, so it is the replay time
/// minus a constant which depends on the zoom (3.8 s at the zoom it was measured at), rounded down.
///
/// - Nothing is known before the offset: whether a label has been played can not be told from a layout which
///   differs per user (panes, indicators), so until the next minute change only the minute clock counts.
/// - At a minute change the replay is exactly at hh:mm:00, which gives the constant: offset = minute - label. The
///   label was rounded down by up to one step, so label + offset - step is never ahead of the replay.
/// - After a zoom, a resize or a move the offset restarts from the bound known until then, which is safe in the same way.
/// - A label which jumps faster than the replay can play (chart dragged) is ignored until the next minute change.
/// - A label which moves back while playing is a chart scrolled into the past: ignored until it is back. Once
///   playback has stopped it is a restart at an earlier time.
/// - The crosshair's time box can hide the right-most labels. A label read whole label spacings left of the view's,
///   with the box over the view's position, is the same view: its time plus that many steps. The labels can be rounded
///   down fractions, so that is known to within a second per label, taken to the safe side (lower to bound, higher to
///   calibrate). A view taken while covered moves to the label which appears right of it in the same way.
/// </summary>
sealed class DeepdomScreenTime(Action<string>? note = null)
{
    // Calibrate with an image from just after the minute change: a later label gives a smaller, safer offset
    const double CalibrateFrom = 0.4, CalibrateUntil = 3;
    const double MaxOffset = 180, JumpAllowance = 1.5;
    const int ViewTolerance = 3, SpacingTolerance = 6; // the spacing was seen from 65 to 69 px at one zoom
    const double ExpectedStepSlack = 0.2;
    const double Jitter = 1.5; // a restart moves further back than a redraw wobbles
    const double MaxStepPixels = 8; // a label step was seen at 4 to 6 px

    readonly Queue<double> _steps = new();
    AxisReading? _view;
    double? _offset;
    DateTime? _label, _rolloverMinute;
    int _labelHidden; // _label is the view's label to within this many seconds (labels hidden by the crosshair)
    double _labelAt, _rolloverAt;
    bool _untrusted;
    bool _stopped; // seen not playing since the last label
    bool _scrolledBack; // the label is left of the one known: ignored until it is back

    public bool Calibrated => _offset is not null;
    /// <summary>
    /// Why the last update gave no time, or null when it gave one. For the display and the log: without numbers, so
    /// a change of it is a change of the reason. One-off events go to the note callback.
    /// </summary>
    public string? Why { get; private set; } = "no axis image yet";

    /// <summary>Why, in a few words for the user: what is going on and what they can do about it.</summary>
    public string? Hint => Why switch
    {
        null => null,
        "no axis image yet" => "Looking for its time axis",
        "its axis label went back while playing (chart scrolled back?): ignored until it is back" =>
            "Chart scrolled back: scroll it to the end",
        "its axis label jumped (chart dragged?): ignored until its next minute change" =>
            "Chart dragged: seconds from its next minute change",
        "only one label of its axis is readable, so a zoom can not be told" =>
            "Only one axis label readable: zoom out a little",
        "its axis is more than a minute past its box: ignored" => "Its axis does not match its replay time",
        _ => "Seconds from its next minute change",
    };

    /// <summary>Seconds per move of the right-most label, as learnt so far.</summary>
    public double StepSeconds => Step;
    /// <summary>The last update saw the time move back: a restart at an earlier time, or a scrolled chart.</summary>
    public bool WentBack { get; private set; }

    /// <summary>The time jumped (Set, reset, typed): start over.</summary>
    public void Reset()
    {
        _view = null;
        _label = _rolloverMinute = null;
        _labelHidden = 0;
        _offset = null;
        _untrusted = _stopped = _scrolledBack = false;
        _steps.Clear();
        Why = "its time jumped: calibrating at its next minute change";
    }

    /// <summary>The minute clock changed while playing: the replay was exactly at this minute at that time.</summary>
    public void Rollover(DateTime minute, double at)
    {
        _rolloverMinute = minute;
        _rolloverAt = at;
        if (!_untrusted) return;
        _untrusted = false;
        _label = null;
        note?.Invoke($"axis trusted again at the minute change {minute:HH:mm}");
    }

    /// <summary>Playback was seen stopped: only then can the time really go back within a minute.</summary>
    public void Stopped() => _stopped = true;

    /// <summary>A replay time Deepdom has certainly reached, or null.</summary>
    public DateTime? Update(AxisReading axis, double frameAt, DateTime minute, int speed, DateTime? knownReached = null)
    {
        WentBack = false;

        // Without the label left of it the zoom can not be checked: only the label itself is usable
        bool canCheckView = axis.StepSeconds > 0;
        if (canCheckView && _view is null) _view = axis;

        // Labels hidden right of the one read: it stands for the view's label, that many steps later
        int hidden = _view is { } view ? Hidden(view, axis) : 0;
        var label = Nearest(minute, axis.SecondOfDay);
        if (hidden > 0) label = label.AddSeconds(hidden * PerLabel(_view!.Value, axis).Step);

        if (canCheckView && hidden == 0 && _view is { } old && Hidden(axis, old) is > 0 and var uncovered)
        {
            // The view was taken while covered and its right-most label is now seen: what is known moves to it
            int step = PerLabel(old, axis).Step;
            _view = axis;
            if (_offset is { } o) _offset = o - uncovered * (step + 1);
            if (_label is { } l)
            {
                _label = l.AddSeconds(uncovered * step);
                _labelHidden += uncovered;
            }
        }
        // Compared with the view at calibration, so that many small zooms can not add up unnoticed
        else if (canCheckView && hidden == 0 && ViewChanged(_view!.Value, axis))
        {
            var was = _view!.Value;
            _view = axis;
            _label = null;
            bool lostCalibration = _rolloverMinute is not null;
            _rolloverMinute = null; // an image from before this can not calibrate the new view
            _steps.Clear();
            RestartFrom(knownReached, label);
            note?.Invoke($"axis view changed (zoom, resize or move: label at {was.Center} px every {was.StepSeconds} s / {was.Spacing} px"
                         + $" -> {axis.Center} px every {axis.StepSeconds} s / {axis.Spacing} px): "
                         + (_offset is not null ? "goes on from the time known"
                             : knownReached is null ? "no time known to go on from, seconds from the next minute change"
                             : "the time known is too far back, seconds from the next minute change")
                         + (lostCalibration ? " (the calibration at the minute change just seen is lost)" : ""));
        }

        if (_label is { } previous)
        {
            double moved = (label - previous).TotalSeconds, passed = Math.Max(0, frameAt - _labelAt);
            // Both stand for the view's label, each to within a second per hidden label
            double slack = hidden == _labelHidden ? 0 : hidden + _labelHidden;
            if (moved + slack < 0)
            {
                if (!_stopped || moved + slack >= -Jitter)
                {
                    // Scrolled back: what is known stays, for when it returns
                    if (!_scrolledBack)
                        note?.Invoke($"axis label went back {-(moved + slack):0.0} s while playing (chart scrolled back, or redrawn): ignored until it is back");
                    _scrolledBack = true;
                    Why = "its axis label went back while playing (chart scrolled back?): ignored until it is back";
                    return null;
                }
                note?.Invoke($"axis went back {-(moved + slack):0.0} s after a stop: a restart at an earlier time, seconds from the next minute change");
                Why = "its chart went back in time: calibrating at its next minute change";
                WentBack = true;
                _offset = null;
                _rolloverMinute = null;
                _label = label;
                _labelHidden = hidden;
                _labelAt = frameAt;
                _stopped = false;
                return null;
            }
            moved -= slack;
            if (_scrolledBack) note?.Invoke("axis label is back");
            _scrolledBack = false;

            // How far the label can move by itself: what was played, and one step of it
            double possible = passed * speed * 1.2 + Math.Max(Step, 2 * SecondsPerPixel(axis));
            if (moved > possible + JumpAllowance)
            {
                note?.Invoke($"axis label jumped {moved:0.0} s in {passed:0.0} s (at most {possible:0.0} s can be played; chart dragged?):"
                             + " ignored until the next minute change");
                _untrusted = true;
                _offset = null;
                _rolloverMinute = null;
                _steps.Clear();
                LearnStep(moved, passed, slack, axis);
            }
            else if (moved > possible + ExpectedStepSlack)
            {
                // A little too far: a zoom or move too small to show in the view. Restart from what is known
                bool lostCalibration = _rolloverMinute is not null;
                _rolloverMinute = null;
                RestartFrom(knownReached, label);
                LearnStep(moved, passed, slack, axis);
                note?.Invoke($"axis label moved {moved:0.0} s in {passed:0.0} s, a little more than can be played ({possible:0.0} s; small zoom or move?): "
                             + (_offset is not null ? "goes on from the time known" : "seconds from the next minute change")
                             + (lostCalibration ? " (the calibration at the minute change just seen is lost)" : ""));
            }
            else if (moved > 0)
            {
                _stopped = false;
                LearnStep(moved, passed, slack, axis, tooFar: false);
            }
        }
        _labelAt = frameAt;
        _label = label;
        _labelHidden = hidden;
        if (_untrusted)
        {
            Why = "its axis label jumped (chart dragged?): ignored until its next minute change";
            return null;
        }

        if (_rolloverMinute is { } exact && frameAt >= _rolloverAt + CalibrateFrom)
        {
            string then = _offset is null ? ", seconds from the next minute change" : ", goes on with the calibration before";
            if (frameAt <= _rolloverAt + CalibrateUntil)
            {
                double offset = (exact - label).TotalSeconds - hidden; // the latest the view's label can be
                if (offset is >= -CalibrateUntil and <= MaxOffset) _offset = offset;
                else note?.Invoke($"calibration at {exact:HH:mm} failed: label {label:HH:mm:ss} gives an offset of {offset:0.0} s"
                                  + $" (allowed {-CalibrateUntil:0} to {MaxOffset:0}){then}");
            }
            else
            {
                note?.Invoke($"calibration at {exact:HH:mm} missed: the first axis image came {frameAt - _rolloverAt:0.0} s after the"
                             + $" minute change (at most {CalibrateUntil:0} s){then}");
            }
            _rolloverMinute = null;
        }

        if (!canCheckView)
        {
            Why = "only one label of its axis is readable, so a zoom can not be told";
            return null;
        }
        if (_offset is not { } known)
        {
            Why = _rolloverMinute is not null ? "calibrating at the minute change just seen"
                : "its axis is read, but not calibrated: waiting for its next minute change";
            return null;
        }
        var bound = label.AddSeconds(known - Step - hidden); // the earliest the view's label can be

        // It can not be past the minute which Deepdom shows
        if (bound >= minute.AddSeconds(62))
        {
            Why = "its axis is more than a minute past its box: ignored";
            return null;
        }
        Why = null;
        return bound < minute ? minute : bound;
    }

    // Zoomed far out the label advances in steps of several seconds
    double Step => _steps.Count == 0 ? 1 : Math.Max(1, _steps.Max());

    /// <summary>
    /// Records one move of the label as its step. Also a move taken for a zoom or a jump: the label moves in steps of
    /// 2 s at 28 to 34 s between labels and of 6 s at 126 s (2026-12-02), and while Step was 1 every such move was
    /// taken for a zoom, so Deepdom's time stood still until each minute change. Safe: a larger step only lowers the
    /// bound (label + offset - Step). A move which was too far counts only up to a few pixels' worth, so a drag does not.
    /// </summary>
    void LearnStep(double moved, double passed, double slack, AxisReading axis, bool tooFar = true)
    {
        if (passed >= 1.5 || slack != 0 || (tooFar && moved > MaxStepPixels * SecondsPerPixel(axis))) return;
        if (moved > Step) note?.Invoke($"axis label steps {moved:0.#} s at a time (the bound counts that much less)");
        _steps.Enqueue(moved);
        if (_steps.Count > 10) _steps.Dequeue();
    }

    // Safe at any value: the replay was at least at knownReached when this label was seen. One at or below 0 still
    // moves on with the label, where none would wait for the next minute change
    void RestartFrom(DateTime? knownReached, DateTime label)
    {
        double? offset = knownReached is { } reached ? (reached - label).TotalSeconds : null;
        _offset = offset is <= MaxOffset ? offset : null;
    }

    /// <summary>
    /// How many labels right of the one read by `left` the label `right` sits, when it lies under what covers the right
    /// of `left` (the crosshair's time box), in the same zoom. Otherwise 0.
    /// </summary>
    static int Hidden(AxisReading right, AxisReading left)
    {
        if (left.CoveredTo <= left.Center || right.Spacing <= 0) return 0;
        if (left.Spacing > 0 && !SameZoom(left, right)) return 0;
        int spacing = PerLabel(right, left).Spacing, distance = right.Center - left.Center;
        int labels = (int)Math.Round((double)distance / spacing);
        if (labels < 1 || Math.Abs(distance - labels * spacing) > ViewTolerance + labels * SpacingTolerance / 2) return 0;
        // A label partly under it is part of its run
        return right.Center >= left.CoveredFrom - ViewTolerance && right.Center <= left.CoveredTo + ViewTolerance ? labels : 0;
    }

    // Step and spacing from one label to the next: with one hidden between the two read (the crosshair's time box)
    // both are a multiple of it, so the smaller of two readings
    static (int Step, int Spacing) PerLabel(AxisReading a, AxisReading b) =>
        a.Spacing > 0 && (b.Spacing <= 0 || a.Spacing <= b.Spacing) ? (a.StepSeconds, a.Spacing) : (b.StepSeconds, b.Spacing);

    static double SecondsPerPixel(AxisReading a) => a.Spacing > 0 ? (double)a.StepSeconds / a.Spacing : 0;

    static bool ViewChanged(AxisReading a, AxisReading b) => Math.Abs(a.Center - b.Center) > ViewTolerance || !SameZoom(a, b);

    // Also when one reading skipped labels: twice the spacing and twice the step is the same scale
    static bool SameZoom(AxisReading a, AxisReading b)
    {
        if (a.Spacing > b.Spacing) (a, b) = (b, a);
        int times = Math.Max(1, (int)Math.Round((double)b.Spacing / a.Spacing));
        return Math.Abs(a.Spacing * times - b.Spacing) <= SpacingTolerance * times
               && Math.Abs(a.StepSeconds * times - b.StepSeconds) <= times;
    }

    static DateTime Nearest(DateTime minute, int secondOfDay)
    {
        var t = minute.Date.AddSeconds(secondOfDay);
        if (t - minute > TimeSpan.FromHours(12)) return t.AddDays(-1);
        if (minute - t > TimeSpan.FromHours(12)) return t.AddDays(1);
        return t;
    }
}

/// <summary>
/// Deepchart's upper bound from its bar countdown.
///
/// With bars of whole minutes the seconds of the countdown give the second within the displayed minute. With
/// shorter bars the result is too late, never too early, which is the safe side.
///
/// - A countdown which stands still says nothing while playing (it could be a stale image): only the moment it
///   changes is used, and the clock extrapolates from there.
/// - While paused the standing value is used, once it had time to settle.
/// - Next to a minute change the minute clock and the countdown can disagree by a minute: those seconds are skipped.
/// </summary>
sealed class DeepchartScreenTime
{
    // The countdown shows 60 - second, rounded up. It is redrawn up to 0.6 s late
    const double RenderDelay = 0.7, SettleTime = 0.6, PausedSlack = 0.2;
    const int TicksToCorrect = 3;

    int? _last;
    double _lastFrameAt;
    int _ticks;
    double? _pausedSince;

    public void Reset()
    {
        _last = null;
        _ticks = 0;
        _pausedSince = null;
    }

    /// <summary>
    /// A time Deepchart has certainly not passed, or null. Ticking: seen counting down several times in a row, so
    /// it may also correct an upper bound which is far too high.
    /// </summary>
    public (DateTime Upper, bool Ticking)? Update(int countdown, double frameAt, double now, DateTime minute, int speed, bool playing)
    {
        bool changed = false;
        if (_last is { } last && countdown != last && frameAt > _lastFrameAt)
        {
            changed = true;
            _ticks = last - countdown is > 0 and <= 3 ? _ticks + 1 : 0;
        }
        _last = countdown;
        _lastFrameAt = frameAt;

        if (playing) _pausedSince = null;
        else _pausedSince ??= now;

        int seconds = countdown % 60;
        if (seconds is <= 1 or >= 57) return null;

        if (playing && changed && _ticks > 0)
        {
            // It just changed to this value: that second of the bar has just begun
            double since = Math.Max(0, now - frameAt) + RenderDelay;
            return (minute.AddSeconds(60 - seconds + since * speed), _ticks >= TicksToCorrect);
        }
        if (!playing && _pausedSince is { } paused && now - paused >= SettleTime)
            return (minute.AddSeconds(61 - seconds + PausedSlack), false);
        return null;
    }
}
