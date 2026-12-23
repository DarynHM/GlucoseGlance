# Security design

GlucoseGlance reads health data and holds a credential for your Nightscout site, so it is built
to expose as little as possible. This page records what was wrong in FloatingGlucose, which it
replaces, and how GlucoseGlance handles each part.

## What was wrong in FloatingGlucose

| Problem | Risk |
|---|---|
| Plain `http://` addresses were accepted for Nightscout. | Readings and the token could be read or changed by anyone on the network path (public Wi-Fi, for example). |
| The access token was sent in the URL (`?token=...`). | URLs end up in server logs, proxy logs and error messages. |
| The token was stored in plain text in `user.config`. | Any program or backup with access to the profile could read it. |
| Where DPAPI was used, the encrypted bytes were turned into text with `Encoding.Default` (which can lose data), the password was encoded as ASCII, and a fixed "entropy" value was hard-coded. | Saved secrets could be silently corrupted; non-ASCII characters were lost. |
| A new `HttpClient` was created for every request. | Socket exhaustion over long uptimes. |
| Old dependencies, including Newtonsoft.Json 9.0.1 (CVE-2024-21907, a denial of service through deeply nested JSON). | A hostile or broken server could hang or crash the app. |
| `Process.Start` was called on a URL taken from settings. | A crafted value could start a program instead of a browser. |
| The bundled weather plugin used plain http. | As above. |

## How GlucoseGlance works

### Connection

- **HTTPS only.** Plain http is allowed only for `localhost` and loopback addresses, for
  people who run Nightscout on the same PC. Addresses with a user name, password, query or
  fragment are rejected, so a token can't be smuggled into the URL.
- **TLS 1.2 or 1.3 only**, via WinHTTP, so Windows handles certificate checks and the
  protocol stays up to date with Windows Update.
- **Redirects are not followed.** A redirect could move the request to a different host or to
  plain http; instead the user is asked to enter the final address.
- **No cookies and no automatic Windows authentication**, so WinHTTP never sends your Windows
  credentials to the site.
- Responses are capped at 256 KB, and JSON is parsed with a maximum depth of 8 (System.Text.Json,
  source-generated), so a hostile server can't exhaust memory or stack.
- Timeouts of 10–15 seconds and one request at a time, so a slow server can't pile up work.
- Only what's needed is downloaded: the last two readings, or, with the graph on, at most 370
  readings from the chosen window (6 hours at most, enough for one reading a minute) and after
  that only readings newer than the last one held. Readings with impossible values or times
  are dropped.

### Access token

- Stored in **Windows Credential Manager** (protected by your Windows sign-in), never in the
  settings file, and never logged.
- The token is used only to ask Nightscout for a short-lived **session token** (JWT, via
  `/api/v2/authorization/request`). Data requests carry only that session token, in an
  `Authorization: Bearer` header, never in the URL.
- On older Nightscout versions without that endpoint, the access token itself is sent as the
  bearer header (still never in the URL).
- The token must be printable ASCII and at most 1024 characters, which rules out header
  injection.
- The app tells you when a token has admin rights, and recommends one with only the
  **readable** role.

### The app itself

- **No third-party packages** in the app: only .NET and Windows itself. (The tests use xUnit.)
  NuGet lock files pin every package, and NuGet audit fails the build on any known
  vulnerability, including in indirect dependencies.
- **Native AOT**: no JIT, no reflection-based serialisation, and a much smaller attack surface
  than a full runtime.
- Runs as the signed-in user (`asInvoker`); never asks for admin rights.
- "Open Nightscout" opens only the validated https (or local http) address from settings.
- Settings are written atomically (to a temporary file, then moved into place), so a crash
  can't leave a half-written file. A damaged file is ignored and defaults are used.
- One copy per Windows session (a named mutex in the session's local namespace).

### Your own font files

Font files are complex binary formats, and font parsers have had security bugs, so a font file
is treated like any other untrusted input:

- Only local `.ttf`, `.otf` and `.ttc` files, by full path. Files on network shares (`\\server\...`)
  and mapped network drives are refused: opening them would make Windows sign in to that server
  with your Windows credentials. Device paths (`\\?\`, `\\.\`) are refused too.
- At most 48 MB. The file is read into memory once and closed, so it isn't kept locked, and is
  re-read only when the font settings change.
- If a file isn't a usable font, or has no digits, the built-in font is shown instead and the
  reason is shown or logged.
- The font is parsed in the app's own process, running as you, without admin rights. As with
  installing a font, only use font files from sources you trust.

### Build and supply chain

- CI runs on GitHub-hosted runners with a read-only token. Only the last step of a release, which
  uploads the finished exe, can write to the repository; releases are started by hand from `main`.
- Actions are pinned to full commit SHAs; Dependabot keeps them and the test packages current.
- Builds are deterministic, and the CI summary and each release show the SHA-256 of the exe.
- All warnings, including the .NET code analysers' recommended rules, fail the build.

## Data sources not included

- **Dexcom Share** is an unofficial, undocumented API that needs your Dexcom account password.
  GlucoseGlance doesn't support it. Use Nightscout's Dexcom bridge (or a similar uploader)
  instead, so your Dexcom password stays with Nightscout.
- The **official Dexcom API** delivers data with a delay (one hour in the US, three elsewhere)
  and needs approval as a developer, so it isn't useful for a live display.

## Known limitations

- Credential Manager protects the token from other Windows users, not from other programs
  running as you. That's the same protection Windows gives to browsers' saved passwords.
- The error log can contain your Nightscout address and error messages, but never the token.
