using System.Drawing;

/// <summary>
/// The right-most time label of Deepdom's axis. StepSeconds and Spacing (to the label left of it) identify the zoom.
/// Only the label row is looked at: what is drawn above it (panes, indicators) depends on the user's layout.
///
/// Zoomed far in the labels show fractions (09:52:19, 09:52:24.75, 09:52:30.5): the whole second is read, rounded
/// down like every label, and the labels are placed by their centre, which is their tick whatever their width.
///
/// CoveredFrom..CoveredTo: something too wide for a label right of it (the crosshair's time box), which can hide the
/// labels right of the one read. Both 0 when nothing is.
/// </summary>
readonly record struct AxisReading(int SecondOfDay, int Center, int StepSeconds, int Spacing, int CoveredFrom = 0, int CoveredTo = 0);

/// <summary>Finds and reads Deepdom's time axis: the bottom row of the chart's native child window.</summary>
sealed class AxisReader
{
    // In device independent pixels, measured from the bottom of the chart
    const float RowTop = 14.4f, RowBottom = 1.6f;
    const float LabelMinWidth = 34, LabelMaxWidth = 72, LabelGap = 5; // 59 wide with two decimals
    const float PointTop = 0.6f, PointMaxWidth = 0.4f; // of the text's height
    const float InkThreshold = 0.4f;

    // One each: the subpixel position and so the best size can differ per label
    readonly DigitReader _last = new(darkText: false, digits: 6);
    readonly DigitReader _previous = new(darkText: false, digits: 6);

    /// <summary>The part of the window which has to be captured.</summary>
    public static Rectangle Needs(Rectangle chart, float scale) =>
        Rectangle.FromLTRB(chart.Left, chart.Bottom - (int)((RowTop + 3) * scale), chart.Right, chart.Bottom);

    public AxisReading? Read(Frame frame, Rectangle chart, float scale)
    {
        chart.Intersect(new Rectangle(0, 0, frame.Width, frame.Height));
        int top = chart.Bottom - (int)MathF.Round(RowTop * scale), bottom = chart.Bottom - (int)MathF.Round(RowBottom * scale);
        if (top <= chart.Top || chart.Width < 100) return null;

        (int second, int center)? last = null;
        int coverFrom = 0, coverTo = 0;
        int x = chart.Right - 2;
        // A few runs at most: the row can hold stray marks and the crosshair's time box at the right
        for (int tries = 0; tries < 6; tries++)
        {
            if (NextRun(frame, chart.Left, x, top, bottom, (int)(LabelGap * scale)) is not { } run) break;
            x = run.Left - 1;
            if (run.Width > LabelMaxWidth * scale && last is null)
            {
                // Labels under it are hidden: the one read next is not the right-most of the view
                coverFrom = run.Left;
                if (coverTo == 0) coverTo = run.Right;
            }
            if (run.Width < LabelMinWidth * scale || run.Width > LabelMaxWidth * scale) continue;

            var reader = last is null ? _last : _previous;
            if (reader.Read(frame.Bgra, frame.Stride, WholeSeconds(frame, run)) is not { } read || SecondOfDay(read.Digits) is not { } second)
            {
                // An unreadable right-most label must not make the one left of it look like the newest
                return last is { } l ? new AxisReading(l.second, l.center, 0, 0, coverFrom, coverTo) : null;
            }
            int center = run.Left + run.Width / 2;
            if (last is not { } newest)
            {
                last = (second, center);
                continue;
            }
            int step = (newest.second - second + 86400) % 86400;
            return new AxisReading(newest.second, newest.center, step, newest.center - center, coverFrom, coverTo);
        }
        return last is { } only ? new AxisReading(only.second, only.center, 0, 0, coverFrom, coverTo) : null;
    }

    /// <summary>
    /// The hh:mm:ss part of a label: what is left of a decimal point. The point is a small mark low in the text,
    /// where a colon also has one high up. Without a point the whole label.
    /// </summary>
    static Rectangle WholeSeconds(Frame frame, Rectangle run)
    {
        int lastInk = -1; // right-most column of the marks before the current one
        for (int x = run.Left; x < run.Right;)
        {
            if (!Lit(x)) { x++; continue; }
            int start = x, high = run.Bottom;
            for (; x < run.Right && Lit(x); x++)
                for (int y = run.Top; y < run.Bottom; y++)
                    if (frame.Luminance(x, y) > InkThreshold) { high = Math.Min(high, y); break; }

            bool point = high >= run.Top + PointTop * run.Height && x - start <= PointMaxWidth * run.Height;
            if (point && lastInk >= 0) return Rectangle.FromLTRB(run.Left, run.Top, lastInk + 1, run.Bottom);
            lastInk = x - 1;
        }
        return run;

        bool Lit(int column)
        {
            for (int y = run.Top; y < run.Bottom; y++)
                if (frame.Luminance(column, y) > InkThreshold) return true;
            return false;
        }
    }

    static Rectangle? NextRun(Frame frame, int left, int from, int top, int bottom, int gap)
    {
        bool Lit(int x)
        {
            for (int y = top; y < bottom; y++)
                if (frame.Luminance(x, y) > InkThreshold) return true;
            return false;
        }

        int right = from;
        while (right >= left && !Lit(right)) right--;
        if (right < left) return null;

        int start = right;
        for (int x = right, empty = 0; x >= left && empty <= gap; x--)
        {
            if (Lit(x)) { start = x; empty = 0; }
            else empty++;
        }

        int first = bottom, last = top;
        for (int y = top; y < bottom; y++)
        {
            for (int x = start; x <= right; x++)
            {
                if (frame.Luminance(x, y) <= InkThreshold) continue;
                first = Math.Min(first, y);
                last = Math.Max(last, y);
            }
        }
        return Rectangle.FromLTRB(start, first, right + 1, last + 1);
    }

    static int? SecondOfDay(int[] d)
    {
        int h = d[0] * 10 + d[1], m = d[2] * 10 + d[3], s = d[4] * 10 + d[5];
        return h < 24 && m < 60 && s < 60 ? h * 3600 + m * 60 + s : null;
    }
}

/// <summary>Finds and reads Deepchart's bar countdown: dark text in a light grey box at the chart's bottom right.</summary>
sealed class CountdownReader
{
    const float SearchWidth = 110, SearchHeight = 70, BoxMinWidth = 24, BoxMinHeight = 12;
    const float BoxLight = 0.72f, InkThreshold = 0.5f;
    const int GreyTolerance = 24;

    readonly DigitReader _reader = new(darkText: true, digits: 4);

    /// <summary>Seconds left in the bar, or null.</summary>
    public static Rectangle Needs(Rectangle chart, float scale) =>
        Rectangle.FromLTRB(chart.Right - (int)(SearchWidth * scale), chart.Bottom - (int)(SearchHeight * scale), chart.Right, chart.Bottom);

    public int? Read(Frame frame, Rectangle chart, float scale)
    {
        chart.Intersect(new Rectangle(0, 0, frame.Width, frame.Height));
        var area = Rectangle.FromLTRB(
            Math.Max(chart.Left, chart.Right - (int)(SearchWidth * scale)),
            Math.Max(chart.Top, chart.Bottom - (int)(SearchHeight * scale)),
            chart.Right, chart.Bottom);
        if (FindBox(frame, area, scale) is not { } box) return null;

        int left = box.Right, right = -1, top = box.Bottom, bottom = -1;
        for (int y = box.Top + 2; y < box.Bottom - 2; y++)
        {
            for (int x = box.Left + 2; x < box.Right - 2; x++)
            {
                if (frame.Luminance(x, y) >= InkThreshold) continue;
                left = Math.Min(left, x);
                right = Math.Max(right, x);
                top = Math.Min(top, y);
                bottom = Math.Max(bottom, y);
            }
        }
        if (right < 0) return null;

        if (_reader.Read(frame.Bgra, frame.Stride, Rectangle.FromLTRB(left, top, right + 1, bottom + 1)) is not { } read) return null;
        var d = read.Digits;
        int seconds = d[2] * 10 + d[3];
        return seconds < 60 ? (d[0] * 10 + d[1]) * 60 + seconds : null;
    }

    static Rectangle? FindBox(Frame frame, Rectangle area, float scale)
    {
        bool Light(int x, int y) => frame.Luminance(x, y) > BoxLight && frame.Saturation(x, y) < GreyTolerance;

        // The box's top edge is a long light run, then follow its left side down
        for (int y = area.Top; y < area.Bottom; y++)
        {
            for (int x = area.Left; x < area.Right; x++)
            {
                if (!Light(x, y)) continue;
                int end = x;
                while (end < area.Right && Light(end, y)) end++;
                if (end - x >= BoxMinWidth * scale)
                {
                    int column = x + 1, bottom = y;
                    while (bottom < area.Bottom && Light(column, bottom)) bottom++;
                    if (bottom - y >= BoxMinHeight * scale) return Rectangle.FromLTRB(x, y, end, bottom);
                }
                x = end;
            }
        }
        return null;
    }
}
