using System.Globalization;
using GlucoseGlance.Glucose;
using GlucoseGlance.Nightscout;
using GlucoseGlance.Settings;
using GlucoseGlance.Windows;
using static GlucoseGlance.Windows.User32;

namespace GlucoseGlance.UI;

/// <summary>What the user chose in the settings window.</summary>
internal sealed record SettingsResult(AppSettings Settings, string? NewToken, bool RemoveToken, bool StartWithWindows);

/// <summary>
/// The settings window, built from standard Windows controls (no UI framework). It is only
/// created while open, so it costs nothing the rest of the time.
/// </summary>
internal sealed unsafe class SettingsWindow : NativeWindow
{
    private const string ClassName = "GlucoseGlance.Settings";
    private const uint Style = WS_CAPTION | WS_SYSMENU | WS_MINIMIZEBOX;
    private const int COLOR_BTNFACE = 15;

    // Layout in device-independent pixels (96 DPI)
    private const int Margin = 16;
    private const int LabelWidth = 200;
    private const int FieldWidth = 260;
    private const int NumberWidth = 80;
    private const int RowHeight = 24;
    private const int RowGap = 8;

    private readonly AppSettings original;
    private readonly bool hadToken;
    private readonly bool startWithWindowsInitially;
    private readonly Action<SettingsResult> onSave;
    private readonly Action<Uri, string?, Action<string>> onTest;
    private readonly Action onClosed;
    private readonly List<Row> rows = [];
    // Numbers always use "." for decimals, whatever the Windows region settings say
    private readonly IFormatProvider culture = AppInfo.Numbers;

    private nint font;
    private uint dpi = 96;
    private GlucoseUnit shownUnit;
    private bool removeToken;
    private bool testing;

    private nint url, token, forgetToken, test, testResult, units;
    private nint urgentHigh, high, low, urgentLow, staleWarning, staleUrgent, refresh, size, opacity;
    private nint alwaysOnTop, clickThrough, lockPosition, startWithWindows, soundAlarms, save, cancel;
    private nint fontList, fontFile, browseFont, boldFont;

    private const string BuiltInFontLabel = "Monaspace Neon (built in)";
    private readonly IReadOnlyList<string> fontNames;

    public SettingsWindow(
        AppSettings settings,
        bool hasSavedToken,
        IReadOnlyList<string> installedFonts,
        Action<SettingsResult> onSave,
        Action<Uri, string?, Action<string>> onTest,
        Action onClosed)
    {
        this.original = settings.Clone();
        this.hadToken = hasSavedToken;
        this.fontNames = installedFonts;
        this.startWithWindowsInitially = StartupRegistration.IsEnabled();
        this.onSave = onSave;
        this.onTest = onTest;
        this.onClosed = onClosed;
        this.shownUnit = settings.Units;

        RegisterClass(ClassName, (nint)(COLOR_BTNFACE + 1));
        const int CW_USEDEFAULT = unchecked((int)0x80000000);
        this.CreateHandle(ClassName, AppInfo.Name + " settings", Style, WS_EX_DLGMODALFRAME, CW_USEDEFAULT, CW_USEDEFAULT, 0, 0);
        this.dpi = Math.Max(96u, GetDpiForWindow(this.Handle));
        this.CreateControls();
        this.LoadValues(settings);
        this.Layout(centre: true);
        ShowWindow(this.Handle, SW_SHOWNORMAL);
        SetForegroundWindow(this.Handle);
        SetFocus(this.url);
    }

    public void BringToFront()
    {
        ShowWindow(this.Handle, SW_SHOWNORMAL);
        SetForegroundWindow(this.Handle);
    }

    protected override nint WndProc(uint msg, nint wParam, nint lParam)
    {
        switch (msg)
        {
            case WM_COMMAND:
                this.OnCommand(LoWord(wParam), HiWord(wParam));
                return 0;

            case WM_CLOSE:
                this.Dispose();
                return 0;

            case WM_DPICHANGED:
                {
                    this.dpi = Math.Max(96u, (uint)LoWord(wParam));
                    var suggested = (RECT*)lParam;
                    SetWindowPos(this.Handle, 0, suggested->Left, suggested->Top, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
                    this.Layout(centre: false);
                    return 0;
                }

            case WM_DESTROY:
                if (this.font != 0)
                {
                    Gdi32.DeleteObject(this.font);
                    this.font = 0;
                }
                break;
        }
        return base.WndProc(msg, wParam, lParam);
    }

    protected override void OnDestroyed() => this.onClosed();

    private void CreateControls()
    {
        this.url = this.AddRow("Nightscout address", this.Edit(ES_AUTOHSCROLL), FieldWidth);
        SendMessageString(this.url, EM_SETCUEBANNER, 1, "https://your-site.example.com");

        this.token = this.AddRow("Access token", this.Edit(ES_AUTOHSCROLL | ES_PASSWORD), FieldWidth);
        SendMessageW(this.token, EM_LIMITTEXT, 1024, 0);

        this.test = this.Button("Test connection", BS_PUSHBUTTON);
        this.forgetToken = this.Button("Forget saved token", BS_PUSHBUTTON);
        this.rows.Add(new Row(0, this.test, (FieldWidth - 8) / 2, Extra: this.forgetToken, ExtraWidth: (FieldWidth - 8) / 2));

        this.testResult = this.Control("STATIC", "", SS_LEFT | SS_NOPREFIX, 0);
        this.rows.Add(new Row(0, this.testResult, FieldWidth, Height: 52));

        this.units = this.Control("COMBOBOX", "", CBS_DROPDOWNLIST | WS_VSCROLL | WS_TABSTOP, 0);
        SendMessageString(this.units, CB_ADDSTRING, 0, "mmol/L");
        SendMessageString(this.units, CB_ADDSTRING, 0, "mg/dL");
        this.AddRow("Units", this.units, 120);

        this.urgentHigh = this.AddRow("Urgent high", this.Edit(0), NumberWidth);
        this.high = this.AddRow("High", this.Edit(0), NumberWidth);
        this.low = this.AddRow("Low", this.Edit(0), NumberWidth);
        this.urgentLow = this.AddRow("Urgent low", this.Edit(0), NumberWidth);
        this.staleWarning = this.AddRow("Stale warning after (minutes)", this.Edit(ES_NUMBER), NumberWidth);
        this.staleUrgent = this.AddRow("Stale urgent after (minutes)", this.Edit(ES_NUMBER), NumberWidth);
        this.refresh = this.AddRow("Check every (seconds)", this.Edit(ES_NUMBER), NumberWidth);
        this.size = this.AddRow($"Size ({AppSettings.MinScale.ToString(this.culture)} to {AppSettings.MaxScale.ToString(this.culture)})", this.Edit(0), NumberWidth);
        this.opacity = this.AddRow("Opacity (30 to 100 %)", this.Edit(ES_NUMBER), NumberWidth);

        this.fontList = this.Control("COMBOBOX", "", CBS_DROPDOWNLIST | WS_VSCROLL | WS_TABSTOP, 0);
        SendMessageString(this.fontList, CB_ADDSTRING, 0, BuiltInFontLabel);
        foreach (var name in this.fontNames)
        {
            SendMessageString(this.fontList, CB_ADDSTRING, 0, name);
        }
        this.AddRow("Font", this.fontList, FieldWidth);

        this.fontFile = this.Edit(0);
        SendMessageW(this.fontFile, EM_LIMITTEXT, 1024, 0);
        SendMessageString(this.fontFile, EM_SETCUEBANNER, 1, "Optional .ttf, .otf or .ttc file");
        this.browseFont = this.Button("Browse...", BS_PUSHBUTTON);
        var fileLabel = this.Control("STATIC", "Or your own font file", SS_LEFT | SS_NOPREFIX, 0);
        this.rows.Add(new Row(fileLabel, this.fontFile, FieldWidth - 100, Extra: this.browseFont, ExtraWidth: 92));
        this.boldFont = this.AddCheck("Bold text");

        this.alwaysOnTop = this.AddCheck("Always show on top of other windows");
        this.clickThrough = this.AddCheck("Click-through (reach the menu from the tray icon)");
        this.lockPosition = this.AddCheck("Lock position and size");
        this.startWithWindows = this.AddCheck("Start with Windows");
        this.soundAlarms = this.AddCheck("Play a sound for urgent readings");

        this.save = this.Button("Save", BS_DEFPUSHBUTTON, IDOK);
        this.cancel = this.Button("Cancel", BS_PUSHBUTTON, IDCANCEL);
    }

    private void LoadValues(AppSettings s)
    {
        SetWindowTextW(this.url, s.NightscoutUrl);
        SendMessageString(this.token, EM_SETCUEBANNER, 1, this.hadToken ? "Saved: type a new one to replace it" : "Read-only token (role: readable)");
        EnableWindow(this.forgetToken, this.hadToken);
        SendMessageW(this.units, CB_SETCURSEL, s.Units == GlucoseUnit.MmolL ? 0 : 1, 0);
        this.ShowThresholds(s.Thresholds, s.Units);
        SetWindowTextW(this.staleWarning, s.StaleWarningMinutes.ToString(this.culture));
        SetWindowTextW(this.staleUrgent, s.StaleUrgentMinutes.ToString(this.culture));
        SetWindowTextW(this.refresh, s.RefreshSeconds.ToString(this.culture));
        SetWindowTextW(this.size, s.Scale.ToString("0.##", this.culture));
        SetWindowTextW(this.opacity, s.OpacityPercent.ToString(this.culture));
        SetCheck(this.alwaysOnTop, s.AlwaysOnTop);
        SetCheck(this.clickThrough, s.ClickThrough);
        SetCheck(this.lockPosition, s.LockPosition);
        SetCheck(this.startWithWindows, this.startWithWindowsInitially);
        SetCheck(this.soundAlarms, s.SoundAlarms);

        // An uninstalled font isn't in the list: show the built-in one, which is what's in use
        var fontIndex = s.FontName.Length == 0 ? 0 : (int)SendMessageString(this.fontList, CB_FINDSTRINGEXACT, -1, s.FontName);
        SendMessageW(this.fontList, CB_SETCURSEL, Math.Max(0, fontIndex), 0);
        SetWindowTextW(this.fontFile, s.FontFile);
        SetCheck(this.boldFont, s.BoldFont);
    }

    private void ShowThresholds(RangeThresholds t, GlucoseUnit unit)
    {
        string Format(double mgDl) => unit == GlucoseUnit.MmolL
            ? GlucoseFormat.ToUnit(mgDl, unit).ToString("0.0", this.culture)
            : Math.Round(mgDl).ToString("0", this.culture);
        SetWindowTextW(this.urgentHigh, Format(t.UrgentHighMgDl));
        SetWindowTextW(this.high, Format(t.HighMgDl));
        SetWindowTextW(this.low, Format(t.LowMgDl));
        SetWindowTextW(this.urgentLow, Format(t.UrgentLowMgDl));
    }

    private void OnCommand(int id, int notification)
    {
        var control = id;
        if (control == IDOK)
        {
            this.Save();
        }
        else if (control == IDCANCEL)
        {
            this.Dispose();
        }
        else if (notification == BN_CLICKED && control == IdOf(this.test))
        {
            this.Test();
        }
        else if (notification == BN_CLICKED && control == IdOf(this.forgetToken))
        {
            this.removeToken = true;
            SetWindowTextW(this.token, "");
            SendMessageString(this.token, EM_SETCUEBANNER, 1, "Will be removed when you save");
            EnableWindow(this.forgetToken, false);
        }
        else if (notification == BN_CLICKED && control == IdOf(this.browseFont))
        {
            if (this.BrowseForFont(GetWindowText(this.fontFile).Trim()) is { } chosen)
            {
                SetWindowTextW(this.fontFile, chosen);
            }
        }
        else if (notification == CBN_SELCHANGE && control == IdOf(this.units))
        {
            var newUnit = SendMessageW(this.units, CB_GETCURSEL, 0, 0) == 0 ? GlucoseUnit.MmolL : GlucoseUnit.MgDl;
            if (newUnit != this.shownUnit && this.TryReadThresholds(this.shownUnit, out var current, out _))
            {
                this.ShowThresholds(current, newUnit);
            }
            this.shownUnit = newUnit;
        }
    }

    private void Test()
    {
        if (this.testing)
        {
            return;
        }
        if (!NightscoutUrl.TryParse(GetWindowText(this.url), out var site, out var error))
        {
            SetWindowTextW(this.testResult, error);
            return;
        }
        var typed = GetWindowText(this.token).Trim();
        this.testing = true;
        EnableWindow(this.test, false);
        SetWindowTextW(this.testResult, "Testing...");
        this.onTest(site, typed.Length > 0 ? typed : null, message =>
        {
            if (this.Handle == 0)
            {
                return; // closed meanwhile
            }
            this.testing = false;
            EnableWindow(this.test, true);
            SetWindowTextW(this.testResult, message);
        });
    }

    private void Save()
    {
        if (!NightscoutUrl.TryParse(GetWindowText(this.url), out var site, out var urlError))
        {
            this.Fail(this.url, urlError);
            return;
        }
        if (!this.TryReadThresholds(this.shownUnit, out var thresholds, out var bad))
        {
            this.Fail(bad, "Enter a number here.");
            return;
        }
        if (!thresholds.IsValid || thresholds.UrgentLowMgDl < 20 || thresholds.UrgentHighMgDl > 600)
        {
            this.Fail(this.urgentHigh, "The limits must go up in order: urgent low, low, high, urgent high.");
            return;
        }
        if (!this.TryReadInt(this.staleWarning, 5, 120, out var warnMinutes) ||
            !this.TryReadInt(this.staleUrgent, warnMinutes + 1, 240, out var urgentMinutes) ||
            !this.TryReadInt(this.refresh, AppSettings.MinRefreshSeconds, AppSettings.MaxRefreshSeconds, out var refreshSeconds) ||
            !this.TryReadDouble(this.size, AppSettings.MinScale, AppSettings.MaxScale, out var scale) ||
            !this.TryReadInt(this.opacity, AppSettings.MinOpacityPercent, 100, out var opacityPercent))
        {
            return; // TryRead already told the user
        }

        var updated = this.original.Clone();
        updated.NightscoutUrl = site.AbsoluteUri;
        updated.Units = this.shownUnit;
        (updated.UrgentLowMgDl, updated.LowMgDl, updated.HighMgDl, updated.UrgentHighMgDl) =
            (thresholds.UrgentLowMgDl, thresholds.LowMgDl, thresholds.HighMgDl, thresholds.UrgentHighMgDl);
        updated.StaleWarningMinutes = warnMinutes;
        updated.StaleUrgentMinutes = urgentMinutes;
        updated.RefreshSeconds = refreshSeconds;
        updated.Scale = scale;
        updated.OpacityPercent = opacityPercent;
        updated.AlwaysOnTop = GetCheck(this.alwaysOnTop);
        updated.ClickThrough = GetCheck(this.clickThrough);
        updated.LockPosition = GetCheck(this.lockPosition);
        updated.SoundAlarms = GetCheck(this.soundAlarms);

        var fontIndex = (int)SendMessageW(this.fontList, CB_GETCURSEL, 0, 0);
        updated.FontName = fontIndex > 0 && fontIndex <= this.fontNames.Count ? this.fontNames[fontIndex - 1] : "";
        var file = GetWindowText(this.fontFile).Trim();
        if (file.Length > 0)
        {
            if (!FontRules.IsAllowedFile(file, out var fontError))
            {
                this.Fail(this.fontFile, fontError);
                return;
            }
            if (!File.Exists(file))
            {
                this.Fail(this.fontFile, "That font file doesn't exist.");
                return;
            }
        }
        updated.FontFile = file;
        updated.BoldFont = GetCheck(this.boldFont);

        var typed = GetWindowText(this.token).Trim();
        this.onSave(new SettingsResult(
            updated.Normalize(),
            typed.Length > 0 ? typed : null,
            this.removeToken && typed.Length == 0,
            GetCheck(this.startWithWindows)));
        this.Dispose();
    }

    /// <summary>Shows the standard Open dialog for font files; returns the chosen path or null.</summary>
    private string? BrowseForFont(string current)
    {
        const string Filter = "Fonts (*.ttf, *.otf, *.ttc)\0*.ttf;*.otf;*.ttc\0\0";
        const string Title = "Choose a font file";
        var buffer = new char[1025];
        if (current.Length < buffer.Length)
        {
            current.CopyTo(buffer); // opens in the current file's folder
        }
        fixed (char* file = buffer)
        fixed (char* filter = Filter)
        fixed (char* title = Title)
        {
            var parameters = new OPENFILENAMEW
            {
                LStructSize = (uint)sizeof(OPENFILENAMEW),
                HwndOwner = this.Handle,
                LpstrFilter = filter,
                NFilterIndex = 1,
                LpstrFile = file,
                NMaxFile = (uint)buffer.Length,
                LpstrTitle = title,
                Flags = Comdlg32.OFN_EXPLORER | Comdlg32.OFN_FILEMUSTEXIST | Comdlg32.OFN_PATHMUSTEXIST |
                    Comdlg32.OFN_HIDEREADONLY | Comdlg32.OFN_NOCHANGEDIR | Comdlg32.OFN_DONTADDTORECENT |
                    Comdlg32.OFN_NONETWORKBUTTON,
            };
            return Comdlg32.GetOpenFileNameW(ref parameters) ? new string(file) : null;
        }
    }

    private bool TryReadThresholds(GlucoseUnit unit, out RangeThresholds thresholds, out nint badControl)
    {
        thresholds = RangeThresholds.Default;
        var values = new double[4];
        nint[] fields = [this.urgentLow, this.low, this.high, this.urgentHigh];
        for (var i = 0; i < fields.Length; i++)
        {
            if (!double.TryParse(ReadNumber(fields[i]), NumberStyles.Float, this.culture, out var value) || !double.IsFinite(value))
            {
                badControl = fields[i];
                return false;
            }
            values[i] = GlucoseFormat.FromUnit(value, unit);
        }
        thresholds = new RangeThresholds(values[0], values[1], values[2], values[3]);
        badControl = 0;
        return true;
    }

    private bool TryReadInt(nint control, int min, int max, out int value)
    {
        if (int.TryParse(GetWindowText(control), NumberStyles.Integer, this.culture, out value) && value >= min && value <= max)
        {
            return true;
        }
        this.Fail(control, $"Enter a whole number from {min} to {max}.");
        return false;
    }

    private bool TryReadDouble(nint control, double min, double max, out double value)
    {
        if (double.TryParse(ReadNumber(control), NumberStyles.Float, this.culture, out value) && value >= min && value <= max)
        {
            return true;
        }
        this.Fail(control, $"Enter a number from {min.ToString(this.culture)} to {max.ToString(this.culture)}.");
        return false;
    }

    private void Fail(nint control, string message)
    {
        MessageBoxW(this.Handle, message, AppInfo.Name, MB_OK | MB_ICONWARNING);
        SetFocus(control);
    }

    // ----- layout -----

    private readonly record struct Row(nint Label, nint Field, int FieldWidth, int Height = RowHeight, nint Extra = 0, int ExtraWidth = 0, bool FullWidth = false);

    private nint AddRow(string label, nint field, int width)
    {
        var labelControl = this.Control("STATIC", label, SS_LEFT | SS_NOPREFIX, 0);
        this.rows.Add(new Row(labelControl, field, width));
        return field;
    }

    private nint AddCheck(string text)
    {
        var check = this.Control("BUTTON", text, BS_AUTOCHECKBOX | WS_TABSTOP, 0);
        this.rows.Add(new Row(0, check, LabelWidth + FieldWidth, Height: 22, FullWidth: true));
        return check;
    }

    private nint Edit(uint extraStyle) => this.Control("EDIT", "", ES_AUTOHSCROLL | WS_TABSTOP | extraStyle, WS_EX_CLIENTEDGE);

    private nint Button(string text, uint style, int id = 0) => this.Control("BUTTON", text, style | WS_TABSTOP, 0, id);

    private int nextId = 100;

    private nint Control(string className, string text, uint style, uint exStyle, int id = 0)
    {
        if (id == 0)
        {
            id = this.nextId++;
        }
        var hwnd = CreateWindowExW(exStyle, className, text, WS_CHILD | WS_VISIBLE | style, 0, 0, 0, 0, this.Handle, id, Instance, 0);
        return hwnd;
    }

    private static int IdOf(nint control) => (int)GetWindowLongPtrW(control, -12 /* GWLP_ID */);

    private void Layout(bool centre)
    {
        int S(int dip) => (int)Math.Round(dip * this.dpi / 96.0);

        if (this.font != 0)
        {
            Gdi32.DeleteObject(this.font);
        }
        this.font = Gdi32.CreateFontW(-S(12), 0, 0, 0, 400, 0, 0, 0, 1, 0, 0, 5, 0, "Segoe UI");

        var y = Margin;
        var fieldX = Margin + LabelWidth;
        foreach (var row in this.rows)
        {
            if (row.Label != 0)
            {
                this.Place(row.Label, Margin, y + 3, LabelWidth - 8, row.Height - 3, S);
            }
            var x = row.FullWidth ? Margin : fieldX;
            // a drop-down list needs room for its list below the box
            var height = row.Field == this.units ? 120 : row.Field == this.fontList ? 320 : row.Height;
            this.Place(row.Field, x, y, row.FieldWidth, height, S);
            if (row.Extra != 0)
            {
                this.Place(row.Extra, x + row.FieldWidth + 8, y, row.ExtraWidth, row.Height, S);
            }
            y += row.Height + RowGap;
        }

        y += 4;
        var buttonsRight = Margin + LabelWidth + FieldWidth;
        this.Place(this.cancel, buttonsRight - 90, y, 90, 28, S);
        this.Place(this.save, buttonsRight - 190, y, 90, 28, S);
        y += 28 + Margin;

        var client = new RECT { Right = S(buttonsRight + Margin), Bottom = S(y) };
        AdjustWindowRectExForDpi(ref client, Style, false, WS_EX_DLGMODALFRAME, this.dpi);
        if (centre)
        {
            var info = new MONITORINFO { CbSize = (uint)sizeof(MONITORINFO) };
            GetCursorPos(out var cursor);
            GetMonitorInfoW(MonitorFromPoint(cursor, MONITOR_DEFAULTTONEAREST), ref info);
            var work = info.RcWork;
            var left = work.Left + ((work.Width - client.Width) / 2);
            var top = work.Top + Math.Max(0, (work.Height - client.Height) / 2);
            SetWindowPos(this.Handle, 0, left, top, client.Width, client.Height, SWP_NOZORDER | SWP_NOACTIVATE);
        }
        else
        {
            SetWindowPos(this.Handle, 0, 0, 0, client.Width, client.Height, SWP_NOMOVE | SWP_NOZORDER | SWP_NOACTIVATE);
        }
    }

    private void Place(nint control, int x, int y, int width, int height, Func<int, int> scale)
    {
        SetWindowPos(control, 0, scale(x), scale(y), scale(width), scale(height), SWP_NOZORDER | SWP_NOACTIVATE);
        SendMessageW(control, WM_SETFONT, this.font, 1);
    }

    /// <summary>A number typed in a box; a "," is accepted as the decimal point too.</summary>
    private static string ReadNumber(nint control) => GetWindowText(control).Trim().Replace(',', '.');

    private static void SetCheck(nint control, bool value) => SendMessageW(control, BM_SETCHECK, value ? 1 : 0, 0);

    private static bool GetCheck(nint control) => SendMessageW(control, BM_GETCHECK, 0, 0) == 1;
}
