# ReplaySync.App

The desktop app (WPF) for the replay sync. The sync itself is `SyncController` in [../ReplaySync](../ReplaySync),
shared with the console.

```bash
cd src/ReplaySync.App
dotnet run -c Release
```

Needs Windows 10 2004 or later. On Windows 10 the two chart windows get a yellow border while their clocks are read
(Windows draws it around every captured window; only Windows 11 lets it be turned off).

## Use

The window has four tabs. At launch it opens **Replay** when both apps are already in replay mode (loaded at a
time), otherwise **Setup**. **On launch nothing is pressed.**

- **Replay**: the Play / Pause button, the speeds, and one status panel per app.
  - **Play** plays Deepdom and syncs: Deepchart starts by itself as soon as it is safely behind, and is paused and
    resumed from then on. While syncing a Deepchart paused by hand follows again.
  - **Pause** pauses both and ends the sync. To run just one app, pause here and use that app's own replay window.
  - **Speed**: x1, x8, x40, x100 or a typed 1 to 100 (then Enter) sets both apps. Above x1 Deepchart is kept
    roughly in sync and may be a little ahead ("Fast forward"). x1 is for trading: Deepchart is held while Deepdom
    plays on fast until it has passed Deepchart, then both go to x1.
  - **▾** shows the details: both bounds and where they come from, the hold reason, rates, Deepdom's axis reader
    and the statistics.
- **Setup**: a date and **Start**. Start resets both replays to that minute and plays them in sync; the window
  switches to Replay, where the panels show each step. Deepdom starts, Deepchart follows a few seconds later, once
  Deepdom is seen past that minute. While an app does not respond it keeps waiting and says so, until it answers,
  exits or you press the stop button (where Play / Pause was).
- **Settings**: margin, hysteresis, catch-up, the green zone and Always on top (on by default). Saved in
  `%LOCALAPPDATA%\DeepReplaySync\settings.json`.
- **Log**: everything the sync did. Hover over the tab for the last line.
- **Closing the window** pauses both, also without the sync. It waits up to 30 s for an app which does not answer,
  then names what it could not pause.

## The status panels

Each panel shows the app's state and its time (Deepdom: the earliest it can be at; Deepchart: the latest;
`hh:mm:??` until its next minute change). The line below says what the screen reading lacks, or what to do.

| Colour | Deepdom | Deepchart |
|---|---|---|
| Grey | Paused, sync off | Paused, sync off |
| Green | Playing (also fast forward), seconds read | Following within the green zone (10 s by default), including the short holds at x1. Fast forward |
| Amber | Paused while syncing, playing on its own, changing speed, time not confirmed yet, seconds not read, a short stall | Further behind than the green zone, held over 10 s, gap not known yet, catching up, Forwarding, slowing to x1, speeds differ, seconds not read |
| Red | Not found, not responding over 3 s, reset or loading, date unreadable, chart not moving | **Ahead**, playing on its own, not found, not responding over 3 s, reset |

The green zone is for display only: the sync itself always just keeps Deepchart from getting ahead.

## For a small gap

The app reads the seconds from the two chart windows:

- **Deepdom**: the time axis at the bottom of the chart. Keep it visible, not scrolled back, not zoomed far out.
- **Deepchart**: the bar countdown at the bottom right. Use bars of one minute or more.

The windows can be covered but not minimized. Without the seconds Deepchart is held until each minute change: safe,
but up to a minute or so behind. The panel's second line says why the seconds are missing.

## Why Deepchart is held

The details (▾) say why the sync keeps Deepchart paused right now, with both bounds and where each comes from
(Deepdom: its axis or its minute only, and why; Deepchart: its countdown, extrapolated or the end of its minute).
The log gets:
- `Holding Deepchart: ...` whenever the reason changes (the normal short holds at x1 share one reason, so they are
  logged once),
- `Deepchart held for 10s: ...` when one hold lasts that long, and `Deepchart plays again after ...s held` after it,
- `Deepdom axis ...` / `Deepdom calibration ...` for every event which costs Deepdom's seconds until its next minute
  change: a zoom or move of its chart, a label jump, a calibration missed at a minute change.

The log is also written to `%LOCALAPPDATA%\DeepReplaySync\logs\<date>.log` (kept 14 days).

## Files

| File | What |
|---|---|
| `SyncRunner.cs` | Runs the controller on its own thread, takes commands, publishes snapshots. |
| `StatusPanels.cs` | What each status panel shows, from a snapshot. |
| `MainWindow.xaml(.cs)` | The window. Never calls UI Automation itself. |
| `Settings.cs` | The saved settings and their valid ranges. |
| `LogFile.cs` | The log as a file per day. |
| `Theme.xaml` | Colours and control styles. |
| `app.ico` | The icon of the exe, the window and the taskbar. |

Only one instance of the app can run. It does not detect the console: don't sync with both at once.
