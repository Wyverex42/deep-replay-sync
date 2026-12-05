# Deep Replay Sync

Keeps the **Deepchart** replay from getting ahead of the **Deepdom** replay, so you can practise with both side by
side, for example with Deepdom for your entry triggers and Deepchart for context, without seeing the future.

Deepchart and Deepdom (by Volumetrica Trading) each run their own market replay, and they don't stay together:
Deepdom usually plays slower than its speed setting, so after a few minutes Deepchart shows bars that Deepdom hasn't
reached yet. Deep Replay Sync watches both replays and keeps pausing and resuming Deepchart so that it always stays
just behind Deepdom.

<img src="assets/screenshot.png" alt="Screenshot" style="max-width: 75%;">

> Deep Replay Sync is an independent project. It is not made, endorsed or supported by Volumetrica Trading. It
> controls the replay windows of their apps from the outside, and a future version of Deepchart or Deepdom can break
> it. Use it at your own risk.

## Contents

- [What it does and what it never does](#what-it-does-and-what-it-never-does)
- [Requirements](#requirements)
- [Installation](#installation)
- [Preparing Deepchart and Deepdom](#preparing-deepchart-and-deepdom)
- [Using the app](#using-the-app)
- [Reading the status panels](#reading-the-status-panels)
- [Settings](#settings)
- [Troubleshooting](#troubleshooting)
- [Known limitations](#known-limitations)
- [Why it works the way it does](#why-it-works-the-way-it-does)

## What it does and what it never does

At normal speed (**x1**), **Deepchart is never ahead of Deepdom.** When the app is unsure where either replay is, it
holds Deepchart back rather than letting it run. You'll sometimes see Deepchart a few seconds behind, but never
ahead.

It only **presses buttons in the two Replay Manage windows** (Play, Pause, the speed buttons, and Reset / Set /
Forward when you start a new replay).

It **never touches your chart or DOM windows**. Those windows contain order buttons, so the app only looks at them,
reading the time on screen (see [below](#why-it-reads-the-screen)). It never clicks, types or sends anything to them.

While syncing it **never pauses or resumes Deepdom on its own**, because that's where you watch for entries and,
ideally, place your orders (see [Where to trade](#where-to-trade-during-a-replay)). Deepdom is only pressed
when you click Play, Pause, a speed or Start in this app, or when you close it.

It **never takes the keyboard focus**, so you can keep typing and clicking in other windows while it runs.

## Requirements

- Windows 10 version 2004 or later, or Windows 11.
- Deepchart and Deepdom installed, each with a replay you can open.
- The [.NET 10 Desktop Runtime (x64)](https://dotnet.microsoft.com/download/dotnet/10.0) (see
  [Installation](#installation)).

## Installation

1. Install the [.NET 10 Desktop Runtime (x64)](https://dotnet.microsoft.com/download/dotnet/10.0) if you don't
   have it yet. If it's missing, Windows offers the download when you start the app.
2. Download `DeepReplaySync-<version>.zip` from the
   [latest release](https://github.com/Wyverex42/deep-replay-sync/releases/latest).
3. Unzip it anywhere and run `DeepReplaySync.exe`. It is a single file: you can move it anywhere and pin it to the
   taskbar.

Windows may warn that the app is from an unknown publisher, because it isn't code-signed. Choose **More info** →
**Run anyway**.

To build it yourself instead, see [CONTRIBUTING.md](CONTRIBUTING.md#making-a-release).

If you run Deepchart or Deepdom **as administrator**, you must run Deep Replay Sync as administrator too. Otherwise
Windows doesn't let it see their windows.

## Preparing Deepchart and Deepdom

1. Start Deepchart and Deepdom and open the **Replay Manage** window in each. Keep both open (they may be behind
   other windows) for as long as you use the sync.
2. Use the same symbol in both.
3. For a sync to within a few seconds, the app needs to read the seconds from two places on screen:
   - **Deepdom:** the time axis at the bottom of the chart. Keep it visible: not scrolled back into the past and not
     zoomed far out.
   - **Deepchart:** the bar countdown at the bottom right of the chart. Use bars of **one minute or longer**.

   These windows can be covered by other windows, but **not minimized**. If the app can't read the seconds, it still
   works, but it holds Deepchart until each new minute, so Deepchart runs up to about a minute behind.

### Where to trade during a replay

For the best results, **we recommend placing your replay trades in Deepdom directly**. Deepdom's replay runs without
interruption. Deepchart is paused every few seconds and runs a few seconds behind Deepdom, so orders placed in
Deepchart are filled against a replay that is behind the one you take your entries from, and that keeps stopping and
starting. Use Deepchart for context: bars, key levels, volume profile.

### The yellow border on Windows 10

On **Windows 10** the two chart windows get a **yellow border** while the app reads them. Windows adds this border to
every window a program captures, and only Windows 11 lets an app turn it off. It isn't part of the image and
disappears when you close the app.

## Using the app

The window has four tabs: **Replay**, **Setup**, **Settings** and **Log**. It opens on Replay if both apps already
have a replay loaded, otherwise on Setup. **Nothing is pressed when the app starts.**

### Starting a new replay (Setup)

1. Go to **Setup**.
2. Type the date and minute to start at, **the way Deepdom's Replay Manage window shows it**, for example
   `06/01/2026 10:15`.
3. Press **Start**.

Both replays are reset to that minute and loaded. The app switches to Replay, where the panels show each step.
Loading takes from about a minute to several minutes, mostly in Deepdom. When both are loaded, Deepdom starts
playing, and Deepchart follows a few seconds later, once Deepdom has certainly passed the start minute.

If an app stops responding during loading, the app waits for it and says so. Press the stop button (where Play /
Pause usually is) to cancel the start.

> Deepdom sometimes crashes while loading a replay. That is a Deepdom problem, not caused by the sync, but the start
> is where you'll see it. The panel tells you when Deepdom has gone away. Restart it and try again.

### Syncing a replay that is already loaded (Replay)

If you already set both replays to roughly the same time in their own Replay Manage windows, press **Play** on the
Replay tab:

- Deepdom starts playing.
- Deepchart starts by itself once it is safely behind Deepdom, and from then on is paused and resumed as needed.
- If Deepchart is far behind (90 seconds by default), it is jumped forward to the minute Deepdom shows.
- If Deepchart starts out ahead of Deepdom, it is held until Deepdom passes it. Deepchart can't be moved backwards
  without reloading it, so set it to an earlier time by hand if you don't want to wait.

**Pause** pauses both replays and ends the sync. To run just one app on its own, pause here and use that app's own
Replay Manage window.

While syncing, if you pause Deepchart by hand it starts following again by itself: either both play in sync, or
neither does.

### Speeds

The **x1, x8, x40 and x100** buttons, or a number from 1 to 100 typed into the box next to them (then Enter), set
both apps to that speed.

- **x1** is for trading. Deepchart never gets ahead.
- **Above x1** (fast forward) is for skipping to the part of the session you want to trade. Deepchart is kept
  roughly with Deepdom and may be a little ahead or behind, by about one second of playback (so about 40 replay
  seconds at x40, 100 at x100). The panel says "Fast forward" while this is going on.
- **Going back to x1:** Deepchart is held while Deepdom keeps playing fast until it has certainly passed Deepchart,
  then both are slowed to x1. Wait until both panels show x1 before you read the chart and trade.

The fastest speed offered is x100. At x200 and x400 Deepdom froze and its chart stopped drawing in testing.

If you change the speed in one of the apps directly, the sync follows it, but doesn't copy it to the other app. A
warning shows when the two speeds differ.

### Closing

Closing the window **pauses both replays**, also if the sync was off. If an app doesn't answer, it waits up to 30
seconds and then tells you which app it couldn't pause.

Always close the app through its window. If it is killed or crashes while Deepchart is playing, Deepchart keeps
playing on its own and nothing holds it back any more.

### Details and log

The **▾** button on the Replay tab shows the details: where each replay is estimated to be and how that was worked
out, why Deepchart is being held, how fast each app is really playing, and some statistics.

The **Log** tab lists everything the sync did. Hover over the tab for the latest line. The log is also saved to
`%LOCALAPPDATA%\DeepReplaySync\logs\` (kept for 14 days). Please attach it when you report a problem.

## Reading the status panels

The Replay tab has one panel per app. Each shows the app's state and its replay time: for Deepdom the earliest it can
be at, for Deepchart the latest. While the seconds are not known yet the time shows as `hh:mm:??`. The line below
says what is missing or what to do.

| Colour | Deepdom | Deepchart |
|---|---|---|
| Grey | Paused, sync off | Paused, sync off |
| Green | Playing (also fast forward), seconds read | Following closely (within 10 s by default), including the short pauses at x1, or fast forward |
| Amber | Paused while syncing, playing on its own, changing speed, time not confirmed yet, seconds not read, a short stall | Further behind than the green zone, held for over 10 s, gap not known yet, catching up, slowing to x1, speeds differ, seconds not read |
| Red | Not found, not responding for over 3 s, reset or loading, date unreadable, chart not moving | **Ahead**, playing on its own, not found, not responding for over 3 s, reset |

Frequent short pauses of Deepchart are normal at x1: Deepdom usually plays slower than Deepchart, so Deepchart has to
wait for it, sometimes for 40 % of the time.

## Settings

| Setting | Default | What it does |
|---|---|---|
| Pause closer than (s) | 0.5 | Deepchart is paused when it is less than this many replay seconds behind Deepdom. Can't be set below 0.5. |
| Resume after a further (s) | 0.5 | Deepchart is resumed when it is this much further behind. Higher means fewer but longer pauses. |
| Forward when behind by (s) | 90 | When Deepchart is further behind than this, it is jumped forward to the minute Deepdom shows. |
| Green while behind by up to (s) | 10 | Display only: when Deepchart's panel turns from green to amber. |
| Always on top | on | Keeps the app's window above the trading windows. |

Press **Apply** to use and save them, **Defaults** to fill in the defaults. They are saved in
`%LOCALAPPDATA%\DeepReplaySync\settings.json`.

## Troubleshooting

**"Replay Manage window not found"**: Open the Replay Manage window in that app. If the app runs as administrator,
run Deep Replay Sync as administrator too.

**Deepchart is a minute or so behind / "seconds not read"**: The app can't read the time on screen. Check that the
chart window isn't minimized, that Deepdom's time axis is visible and not scrolled back or zoomed far out, and that
Deepchart uses bars of one minute or longer. The panel's second line says which one is the problem.

**"Confirmed at its next minute change"**: Right after the app starts, after a jump or after you changed Deepdom's
date, the app waits for Deepdom's clock to move on to the next minute before trusting it. Deepchart is held for up
to a minute, once.

**"Chart not moving"**: Deepdom's replay clock moves on but its chart doesn't: it has frozen or you scrolled it back.
Deepchart is held until the chart moves again. Scroll the chart back to the present. If it is frozen, pause and
restart Deepdom.

**"Not responding"**: The app isn't answering. Deepdom does this for a few seconds now and then, more often at high
speeds. If Deepchart is the one not responding, it can't be paused until it answers again.

**Deepdom crashed**: After a restart Deepdom is at an earlier time than Deepchart, so Deepchart is held until
Deepdom passes it. That can take a long time. Use Setup to start both again at the same minute.

**Use the app or the console, not both**: The repository also contains a console version for developers. Running both
at the same time makes them fight over Deepchart.

## Known limitations

- **Up to a minute of lag once** after starting the app, or after Deepdom's time jumped, until Deepdom's next minute
  change.
- **Bars shorter than one minute** in Deepchart make its countdown useless for this. It stays safe, but about 30
  seconds behind.
- **Tested on one machine** (dark theme, 125 % display scaling, Windows 10). Other themes and scalings may
  stop the screen reading from working. The app then stays safe but falls back to about a minute of lag. Please
  report it if that happens.
- **Fast forward is coarse**: at x100 Deepchart can end up from about 3 minutes behind to 1 minute ahead of Deepdom.
  This is corrected when you slow down to x1.
- **Catching up is to the minute**: a jump forward lands on the minute Deepdom shows, so up to 60 seconds behind
  Deepdom. The normal sync takes over from there.
- **Deepchart can't be held while it isn't responding.** It's held as soon as it answers again.

## Why it works the way it does

### Why Deepdom leads and Deepchart follows

Deepdom is where you watch the order flow for your entry triggers, and where we recommend placing your trades. So
the app keeps out of its way: interrupting Deepdom's replay as an entry sets up, or while you have a position open,
would be the worst possible moment for a surprise. Deepchart gives the context (bars, key levels, volume profile),
and it can be paused every few seconds without losing anything.

Deepdom is also the slow one. On the test laptop it played at only 0.57x to 0.89x of its speed setting, with stalls
of up to 15 seconds, while Deepchart played at almost exactly x1. The slower app has to set the pace.

Finally, Deepchart is much easier to move. It can be paused, resumed and jumped forward instantly. The only way to
move Deepdom is Reset and Set, which reloads the data for one to three minutes, and sometimes crashes Deepdom.

### Why it reads the screen

Neither app has a way for other programs to ask "what time is the replay at?" The only replay time either app
offers to other programs is the date box in the Replay Manage window, and that shows **minutes only**. Syncing by the
minute would mean Deepchart is either up to a minute behind or up to a minute ahead, and ahead is not acceptable.

The seconds are only visible as pixels: Deepdom's time axis under its chart and Deepchart's bar countdown. These are
drawn as images, with no text that Windows could hand to another program. So the app captures just those two thin
strips of the screen (that's the yellow border on Windows 10) and reads the digits by comparing them with the
Segoe UI digits the apps draw. Windows' own text recognition only read 60 % of the small axis labels correctly. The
digit matching read all 261 test frames correctly.

Reading the screen has limits. Deepdom's axis labels move as you zoom and scroll, and a crosshair or a frozen chart
can hide or stop them. The app therefore only trusts what it has just seen and checks it again at every minute change.
When in doubt, it falls back to the minute and holds Deepchart.

Deepdom also has no indicator or plug-in support that could report its time from inside the app. Deepchart has one,
but Deepchart was never the problem.

### How much lag to expect

At x1, with both clocks read from the screen:

| Situation | Deepchart behind Deepdom |
|---|---|
| Normal, after the first minute change | about **4 seconds** typically (never under about 2 in testing) |
| Before Deepdom's first minute change | up to a minute, once |
| Seconds can't be read | up to about a minute |
| Deepdom stalls or freezes | Deepchart waits as long as Deepdom does |

The app never guesses ahead how far Deepdom will have played, because Deepdom's speed jumps around too much. It only
counts what it has seen Deepdom play. That costs a few seconds of lag, and it is why Deepchart is never ahead.

### What would make it better

Changes in Deepdom would make this much simpler and closer. If you'd find this useful too, please ask Volumetrica
for them:

- **Time & Sales that updates during replays.** In a Deepdom replay the Time & Sales list is filled when the replay
  starts and then stands still. If it kept printing trades as they are replayed, every printed trade would be proof
  of how far Deepdom has played, independent of chart layout, zoom or theme, with no screen reading of the axis.
- **The replay time in seconds** in the Replay Manage window (or any text other programs can read), not only the
  minute. That would replace all of the screen reading.
- **Linked replays**: Deepchart following Deepdom's replay clock directly, inside the apps. That would make this tool
  unnecessary.
- **A Forward button in Deepdom** like Deepchart's, so that jumping ahead doesn't need a full reload (which is slow
  and sometimes crashes).

## Contributing

Bug reports with the log file attached are very welcome. For building, the code layout and the rules every change has
to follow, see [CONTRIBUTING.md](CONTRIBUTING.md).

## License

[MIT](LICENSE)
