# GlucoseGlance

A tiny always-on-top box for Windows that shows your current glucose from
[Nightscout](https://nightscout.github.io/): the value and a trend arrow, coloured by range.

![GlucoseGlance showing 6.5, a rising arrow, the change, the age and a 3-hour graph](docs/screenshot.png)

It is a from-scratch rewrite of [FloatingGlucose](https://github.com/dabear/FloatingGlucose),
built to use as few resources as possible and to handle your Nightscout access safely.

> **Not a medical device.** GlucoseGlance is a convenience display. Don't make treatment
> decisions from it; always check your CGM or meter.

## Features

- Value and trend arrow (⇈ ↑ ↗ → ↘ ↓ ⇊), coloured green, yellow or red by your own limits,
  in mmol/L or mg/dL. Decimals always use a dot (6.5), whatever your Windows region settings.
- Optional extras under the value: the change since the last reading, how long ago the reading
  was taken, and a graph of the last 1 to 6 hours with your target range shaded.
- Your choice of font: the built-in Monaspace Neon, any font installed on your PC, or your own
  `.ttf`, `.otf` or `.ttc` file, optionally in bold. The box resizes to fit.
- Corners from square to fully round, and any size and opacity. Settings use sliders, and every
  change to the look shows on the box straight away (Cancel puts it back).
- Old readings are never shown as current: after 15 minutes (you can change this) the box shows
  **Stale**, and after 30 it turns red.
- CGM error codes (which Nightscout stores as values below 39 mg/dL) are never shown as glucose.
  The last real reading stays until a new one arrives or it goes stale.
- The tray icon shows the trend arrow in the reading's colour (or, if you prefer, the value or a
  plain coloured dot). Hover it for details: value, change since the last reading and age.
- Drag the box to move it; drag an edge to resize it. Optional click-through, lock position and
  always-on-top.
- Optional sound for urgent readings, with snooze (30 minutes or 2 hours) from the menu.
  A new urgent low still sounds, and ends the snooze, unless you snoozed during an urgent low.
- Start with Windows, if you want it.

## Install

1. Download `GlucoseGlance-win-x64.zip` from the [latest release](../../releases/latest) and unzip
   it anywhere.
2. Run `GlucoseGlance.exe`. It's a single native file: no .NET install needed.
3. In Settings, enter your Nightscout address and, if your site isn't public, an access token.

### Which token to use

In Nightscout open **Admin tools**, add a subject (e.g. "GlucoseGlance") with only the
**readable** role, and paste its access token into Settings. Don't use your `API_SECRET`.
GlucoseGlance warns you if the token you test has admin rights.

## Using it

| Do this | To |
|---|---|
| Right-click the box or click the tray icon | Open the menu: Settings, Open Nightscout, Refresh now, snooze alarms, lock, Exit |
| Drag the box | Move it |
| Drag an edge of the box | Resize it |
| Hover the tray icon | See value, change, age and any connection problem |

With click-through on, the box ignores the mouse; use the tray icon for the menu.

## Resource use

GlucoseGlance is written directly against the Windows API (no UI framework), compiled with
Native AOT and published as one native exe. It wakes up once per refresh (every 60 seconds by
default), asks Windows to run it in efficiency mode, and uses timers Windows can batch with
others to save power. Each refresh asks only for the newest readings; with the graph on, the
history is downloaded once and then only readings newer than the last one held are fetched.

Measured on Windows 11, while showing a reading:

| | Old FloatingGlucose (.NET Framework, WinForms) | GlucoseGlance, debug build (JIT) |
|---|---|---|
| Working set | 61 MB | 42 MB |
| Private memory | 34.5 MB | 13.5 MB |
| CPU per minute | | about 0.1 s |

The release build uses less again. Both builds side by side on a GitHub Windows
Server 2025 runner, showing a reading without the graph (CPU averaged over two minutes):

| | Debug build (JIT) | Release build (Native AOT) |
|---|---|---|
| Working set | 25.0 MB | 12.8 MB |
| Private memory | 9.6 MB | 6.8 MB |
| CPU per minute | 0.008 s | under 0.01 s |

The two tables come from different computers, so compare within a table, not between them.

## Where things are stored

| What | Where |
|---|---|
| Settings (no secrets) | `%APPDATA%\GlucoseGlance\settings.json` |
| Access token | Windows Credential Manager, as `GlucoseGlance/Nightscout` |
| Error log (max 64 KB) | `%LOCALAPPDATA%\GlucoseGlance\error.log` |
| Start with Windows | `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`, value `GlucoseGlance` |

To remove GlucoseGlance completely: turn off Start with Windows, exit it, delete the exe and the
two folders above, and remove `GlucoseGlance/Nightscout` in Credential Manager (or use
**Forget saved token** in Settings first).

## Security

See [docs/security.md](docs/security.md) for what was wrong in the old app and how this one
works, and [SECURITY.md](SECURITY.md) to report a problem.

## Building

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download). For the native exe you also
need the **MSVC build tools** and a **Windows SDK** (the "Desktop development with C++" workload
in Visual Studio, or just those two components).

```powershell
dotnet test --solution GlucoseGlance.slnx
```

```powershell
dotnet publish src/GlucoseGlance -c Release -r win-x64 -o publish
```

Without the C++ tools, `dotnet build` and `dotnet run --project src/GlucoseGlance` still work,
as a regular .NET app.

To try a debug build beside the copy you use every day, give it its own profile. It then has
its own settings (`%APPDATA%\GlucoseGlance-test`), saved token and Start with Windows entry,
and doesn't count as a second copy. Release builds ignore this.

```powershell
$env:GLUCOSEGLANCE_PROFILE = 'test'; dotnet run --project src/GlucoseGlance
```

### Releasing

Set `<Version>` in `Directory.Build.props`, merge that to `main`, then run the
[Release](../../actions/workflows/release.yml) workflow. It builds and tests `main` and publishes
the exe as a release with that version. It stops if the version has already been released.

### Layout

| Folder | Contents |
|---|---|
| `src/GlucoseGlance.Core` | Platform-free logic: Nightscout client, glucose formatting, display state, settings. Unit tested. |
| `src/GlucoseGlance` | The Windows app: Win32 windows, GDI+ drawing, tray icon, WinHTTP, Credential Manager. |
| `tests/GlucoseGlance.Tests` | xUnit tests for the core. |

## Licence

GPL-3.0, like FloatingGlucose, which the display design is based on. The bundled Monaspace Neon
font is © GitHub, under the SIL Open Font License (`Licenses\Monaspace-OFL.txt`).
