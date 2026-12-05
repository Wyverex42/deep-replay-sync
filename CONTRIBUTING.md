# Contributing

Thanks for helping. This page is for developers. For using the app, see the [README](README.md).

Read [docs/findings.md](docs/findings.md) before changing anything that decides when Deepchart plays. It records how
the two apps behave, the measurements, the sync algorithm and the open issues. Most of the rules below come from
something that went wrong.

## Reporting bugs

Please include:

- What you did and what happened, with the time it happened.
- The log for that day from `%LOCALAPPDATA%\DeepReplaySync\logs\`.
- Your Windows version, display scaling, the Deepchart and Deepdom versions and theme, and the bar size in Deepchart.
- A screenshot of the status panels with the details (▾) open, if you can.

## Repository layout

| Path | What |
|---|---|
| [src/ReplaySync](src/ReplaySync) | The sync engine (`SyncController`), the clocks, the screen reading, and a console front end. See its [README](src/ReplaySync/README.md) for the options and files. |
| [src/ReplaySync.App](src/ReplaySync.App) | The WPF desktop app on top of the engine. See its [README](src/ReplaySync.App/README.md). |
| [src/ReplayProbe](src/ReplayProbe) | Read-only UI Automation probe: dumps what the two apps expose. Use it to check AutomationIds after an app update. See its [README](src/ReplayProbe/README.md). |
| [scripts/uia.ps1](scripts/uia.ps1) | Small PowerShell UI Automation helper for poking at the replay windows by hand. |
| [docs/findings.md](docs/findings.md) | Everything learned about the two apps, and the design of the sync. |

## Building and running

Requires Windows 10 2004 or later and the .NET 10 SDK.

```bash
dotnet build DeepReplaySync.slnx
```

The desktop app:

```bash
cd src/ReplaySync.App
dotnet run -c Release
```

The console, which has extra options for measuring and scripted test runs (`--trace`, `--plan`, `--speed-test`):

```bash
cd src/ReplaySync
dotnet run                                        # measure only, touch nothing
dotnet run -- --auto                              # sync replays which are already running
dotnet run -- --start "06/01/2026 10:15" --auto   # clean start at that minute, then sync
```

Keys: `A` toggles the correction, `P` plays in sync, `Space` pauses both, `1` to `4` set x1 / x8 / x40 / x100, `Q`
quits.

The probe:

```bash
cd src/ReplayProbe
dotnet run                    # dump the controls of both apps to probe-output/
dotnet run -- --watch 15      # and report which texts change while the replays play
```

If Deepchart and Deepdom run as administrator, every tool must too, or UI Automation sees nothing.

## Rules every change must keep

These are the product's guarantees. A change that breaks one won't be merged, however much it improves the lag.

- **At x1 Deepchart must never be ahead of Deepdom.** Any uncertainty must hold Deepchart back, never let it run.
  Deepdom's position is a lower bound that moves only with what was seen; it is never extrapolated. Deepchart's is an
  upper bound. Above x1 (fast forward, never traded) Deepchart is kept close and may be a little ahead. Slowing to x1
  holds it until Deepdom is certainly ahead.
- **Never touch Deepdom's playback while syncing.** The user takes entry triggers there and is
  advised to trade there. Only the user's own clicks may press it:
  the master Play / Pause, the speed buttons, a clean start, and closing the app (which pauses both).
- **Only touch the Replay Manage windows.** The chart and DOM windows contain live order buttons. Their pixels may be
  read through Windows Graphics Capture, but never send them input, focus or window messages.
- **Never take the focus.** UI Automation clients must set `AutoSetFocus = 0`, or every press activates the target
  window.
- **Find elements by AutomationId** (real `x:Name`s), never by class name: the class names are obfuscated and change
  between versions.
- **A failed read is not a state.** A timeout or exception from an app never means "paused" or "disabled", and a
  timed-out press may still be carried out later. Look at the state before pressing again.

## Testing

There is no automated test project in the repository yet. The simulations and fake replay windows used during
development (see "How it was verified" in [docs/findings.md](docs/findings.md)) are not checked in.

Keep testing proportionate to the change:

| Change | Testing |
|---|---|
| UI, text, icon, docs | Build only |
| Bug fix | One reproduction before and after |
| Rules that decide when Deepchart may play | Also a safety run: at least 5 minutes at x1 with the sync on, checking Deepchart is never ahead (the log and the details show the worst gap) |

Testing against the real apps changes your replay. Before you run something that presses buttons, know what it will
press. `dotnet run` in `src/ReplaySync` without `--auto` and the probe press nothing.

Useful for measurements: `--trace` logs every change of the date boxes, play states, speeds and screen clocks, and
`--plan "0:play,30:x40,90:x1,300:pause,305:quit"` runs timed commands so a run can be repeated.

## Making a release

A release is one zip with `DeepReplaySync.exe` (a single file which uses the installed .NET 10 Desktop Runtime,
x64), `README.md` and `LICENSE`.

1. Push a tag `v<major>.<minor>.<patch>` on the commit to release:

   ```bash
   git tag v1.0.0
   git push origin v1.0.0
   ```

2. The [Release workflow](.github/workflows/release.yml) builds the zip and creates a **draft** release with it, with
   install notes and the changes since the last release.
3. On GitHub, under Releases, check the draft and publish it.

To build the same zip locally: `./scripts/release.ps1 -Version 1.0.0` (PowerShell). It lands in `artifacts/`. The
build settings are in [src/ReplaySync.App/Properties/PublishProfiles/Release.pubxml](src/ReplaySync.App/Properties/PublishProfiles/Release.pubxml).

## Pull requests

- Keep each pull request to one change, and say in the description how you tested it.
- If you learn something new about how Deepchart or Deepdom behave, add it to [docs/findings.md](docs/findings.md)
  with the date, so the next person doesn't have to find it again.
- Update the user guide in the [README](README.md) when the app's behaviour or wording changes.
