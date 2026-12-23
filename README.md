# GlucoseGlance

A tiny always-on-top box for Windows that shows your current glucose from
[Nightscout](https://nightscout.github.io/): the value and a trend arrow, coloured by range.

![GlucoseGlance showing 6.5, a rising arrow, the change, the age and a 3-hour graph](docs/screenshot.png)

> **Not a medical device.** GlucoseGlance is a convenience display. Don't make treatment
> decisions from it; always check your CGM or meter.

## Features

- mmol/L or mg/dL, coloured by your own limits, with optional change, age and 1 to 6 hour graph.
- Old readings are marked **Stale**, and CGM error codes are never shown as glucose.
- Optional alarm sound for urgent readings, with snooze. A new urgent low ends the snooze, unless
  you snoozed during an urgent low.
- Your choice of font, size, shape and opacity, with optional click-through and position lock.
- Tray icon showing the trend, value or a coloured dot.
- Light: one native exe, about 13 MB of memory in [our test](docs/building.md#measured-resource-use).
- Private: it talks only to your Nightscout site, over HTTPS, and keeps your token in Windows
  Credential Manager. See the [security design](docs/security.md).

## Install

1. Download `GlucoseGlance-win-x64.zip` from the [latest release](../../releases/latest), unzip it
   anywhere and run `GlucoseGlance.exe`. You don't need to install .NET. The exe isn't
   code-signed, so Windows may warn you the first time.
2. In Settings, enter your Nightscout address.
3. If your site isn't public, add an access token. In Nightscout's **Admin tools**, create a
   subject with only the **readable** role and use its token. Don't use your `API_SECRET`.

Drag the box to move it, drag an edge to resize it, and right-click it or click the tray icon for
the menu.

## Uninstall

Click **Forget saved token** and turn off Start with Windows in Settings, then exit and delete the
exe, `%APPDATA%\GlucoseGlance` (settings) and `%LOCALAPPDATA%\GlucoseGlance` (error log).

## More

- [Building, releasing and code layout](docs/building.md)
- [Reporting a security problem](SECURITY.md)

## Licence

GPL-3.0. GlucoseGlance is a from-scratch rewrite of
[FloatingGlucose](https://github.com/dabear/FloatingGlucose), which its display design is based on.
The bundled Monaspace Neon font is © GitHub, under the
[SIL Open Font License](src/GlucoseGlance/Fonts/OFL.txt).
