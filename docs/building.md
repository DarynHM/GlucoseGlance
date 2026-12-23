# Building GlucoseGlance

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

## Releasing

Set `<Version>` in `Directory.Build.props`, merge that to `main`, then run the
[Release](../../../actions/workflows/release.yml) workflow. It builds and tests `main` and publishes
the exe as a release with that version. It stops if the version has already been released.

## Layout

| Folder | Contents |
|---|---|
| `src/GlucoseGlance.Core` | Platform-free logic: Nightscout client, glucose formatting, display state, settings. Unit tested. |
| `src/GlucoseGlance` | The Windows app: Win32 windows, GDI+ drawing, tray icon, WinHTTP, Credential Manager. |
| `tests/GlucoseGlance.Tests` | xUnit tests for the core. |

## Measured resource use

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
