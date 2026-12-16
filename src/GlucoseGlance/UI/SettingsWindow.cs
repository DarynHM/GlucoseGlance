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
/// The settings window: four tabs of standard Windows controls (tabs, sliders, spinners), no UI
/// framework. Appearance changes show on the glance box straight away and Cancel puts them
/// back. The window only exists while open, so it costs nothing the rest of the time.
/// </summary>
internal sealed unsafe class SettingsWindow : NativeWindow
{
    private const string ClassName = "GlucoseGlance.Settings";
    private const uint Style = WS_CAPTION | WS_SYSMENU | WS_MINIMIZEBOX | WS_CLIPCHILDREN;
    private const string BuiltInFontLabel = "Monaspace Neon (built in)";

    // Layout in device-independent pixels (96 DPI)
    private const int Margin = 12;
    private const int PagePadding = 16;
    private const int LabelWidth = 160;
    private const int FieldWidth = 260;
    private const int ValueWidth = 70; // the value shown to the right of a slider
    private const int NumberWidth = 76;
    private const int RowHeight = 24;
    private const int RowGap = 10;
    private const int ButtonWidth = 90;
    private const int ButtonHeight = 28;

    private enum Page
    {
        Connection,
        Alerts,
        Appearance,
        Window,
    }

    private static readonly string[] PageNames = ["Connection", "Alerts", "Appearance", "Window"];
    private static bool controlsRegistered;

    private readonly AppSettings original;
    private readonly bool hadToken;
    private readonly bool startWithWindowsInitially;
    private readonly Action<SettingsResult> onSave;
    private readonly Action<Uri, string?, Action<string>> onTest;
    private readonly Func<AppSettings, string?> onPreview;
    private readonly Action onClosed;
    private readonly List<Row> rows = [];
    private readonly List<Slider> sliders = [];
    private readonly Dictionary<nint, nint> spinnerEdits = []; // up-down → its number box
    private readonly List<string> fontChoices = [""]; // the font name behind each list entry; "" is built in
    // Numbers always use "." for decimals, whatever the Windows region settings say
    private readonly IFormatProvider culture = AppInfo.Numbers;

    private nint font;
    private uint dpi = 96;
    private Page page;
    private GlucoseUnit shownUnit;
    private bool removeToken;
    private bool testing;
    private string previewedFontFile = "";
    private int nextId = 100;

    private nint tabs, save, cancel;
    private nint url, token, forgetToken, test, testResult;
    private nint units, urgentHigh, high, low, urgentLow, soundAlarms;
    private nint fontList, fontFile, browseFont, boldFont, fontStatus, showDelta, showAge, showGraph, trayStyle;
    private nint alwaysOnTop, clickThrough, lockPosition, startWithWindows;
    private readonly List<nint> unitLabels = [];
    private Slider refresh = null!, staleWarning = null!, staleUrgent = null!;
    private Slider size = null!, opacity = null!, corners = null!, graphHours = null!;

    public SettingsWindow(
        AppSettings settings,
        bool hasSavedToken,
        IReadOnlyList<string> installedFonts,
        Action<SettingsResult> onSave,
        Action<Uri, string?, Action<string>> onTest,
        Func<AppSettings, string?> onPreview,
        Action onClosed)
    {
        this.original = settings.Clone();
        this.hadToken = hasSavedToken;
        this.startWithWindowsInitially = StartupRegistration.IsEnabled();
        this.onSave = onSave;
        this.onTest = onTest;
        this.onPreview = onPreview;
        this.onClosed = onClosed;
        this.shownUnit = settings.Units;
        this.previewedFontFile = settings.FontFile;

        if (!controlsRegistered)
        {
            var init = new INITCOMMONCONTROLSEX
            {
                DwSize = (uint)sizeof(INITCOMMONCONTROLSEX),
                DwICC = Comctl32.ICC_TAB_CLASSES | Comctl32.ICC_BAR_CLASSES | Comctl32.ICC_UPDOWN_CLASS,
            };
            controlsRegistered = Comctl32.InitCommonControlsEx(init);
        }

        RegisterClass(ClassName, (nint)(COLOR_WINDOW + 1));
        const int CW_USEDEFAULT = unchecked((int)0x80000000);
        this.CreateHandle(ClassName, AppInfo.Name + " settings", Style, WS_EX_DLGMODALFRAME, CW_USEDEFAULT, CW_USEDEFAULT, 0, 0);
        this.dpi = Math.Max(96u, GetDpiForWindow(this.Handle));
        this.CreateControls(installedFonts, settings.FontName);
        this.LoadValues(settings);
        this.Layout(centre: true);
        this.ShowPage(Page.Connection);
        ShowWindow(this.Handle, SW_SHOWNORMAL);
        SetForegroundWindow(this.Handle);
        SetFocus(this.url);
    }

    public void BringToFront()
    {
        ShowWindow(this.Handle, SW_SHOWNORMAL);
        SetForegroundWindow(this.Handle);
    }

    /// <summary>Ctrl+Tab and Ctrl+Shift+Tab switch tabs; call before IsDialogMessage.</summary>
    public bool PreTranslate(MSG msg)
    {
        if (msg.Message != WM_KEYDOWN || msg.WParam != VK_TAB || GetKeyState(VK_CONTROL) >= 0 ||
            (msg.Hwnd != this.Handle && !IsChild(this.Handle, msg.Hwnd)))
        {
            return false;
        }
        var step = GetKeyState(VK_SHIFT) < 0 ? -1 : 1;
        var next = (Page)(((int)this.page + step + PageNames.Length) % PageNames.Length);
        SendMessageW(this.tabs, TCM_SETCURSEL, (int)next, 0);
        this.ShowPage(next);
        SetFocus(this.tabs);
        return true;
    }

    protected override nint WndProc(uint msg, nint wParam, nint lParam)
    {
        switch (msg)
        {
            case WM_COMMAND:
                this.OnCommand(LoWord(wParam), HiWord(wParam));
                return 0;

            case WM_HSCROLL when lParam != 0:
                this.OnSlider(lParam);
                return 0;

            case WM_NOTIFY:
                {
                    var header = (NMHDR*)lParam;
                    if (header->HwndFrom == this.tabs && header->Code == TCN_SELCHANGE)
                    {
                        this.ShowPage((Page)(int)SendMessageW(this.tabs, TCM_GETCURSEL, 0, 0));
                        return 0;
                    }
                    if (header->Code == UDN_DELTAPOS)
                    {
                        this.Spin(header->HwndFrom, ((NMUPDOWN*)lParam)->IDelta);
                        return 1; // we changed the number ourselves
                    }
                    break;
                }

            case WM_CTLCOLORSTATIC:
                // Labels, check boxes and sliders on the plain window background
                _ = Gdi32.SetBkColor(wParam, GetSysColor(COLOR_WINDOW));
                _ = Gdi32.SetTextColor(wParam, GetSysColor(lParam == this.fontStatus ? COLOR_GRAYTEXT : COLOR_WINDOWTEXT));
                return GetSysColorBrush(COLOR_WINDOW);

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

    // ----- building the pages -----

    private void CreateControls(IReadOnlyList<string> installedFonts, string savedFont)
    {
        this.tabs = this.Control("SysTabControl32", "", WS_TABSTOP | WS_CLIPSIBLINGS, 0);
        for (var i = 0; i < PageNames.Length; i++)
        {
            fixed (char* text = PageNames[i])
            {
                var item = new TCITEMW { Mask = TCIF_TEXT, PszText = text };
                SendMessageW(this.tabs, TCM_INSERTITEMW, i, (nint)(&item));
            }
        }
        // Behind the controls placed on it
        SetWindowPos(this.tabs, HWND_BOTTOM, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);

        // Connection
        var p = Page.Connection;
        this.url = this.AddRow(p, "Nightscout address", this.Edit(ES_AUTOHSCROLL), FieldWidth);
        SendMessageString(this.url, EM_SETCUEBANNER, 1, "https://your-site.example.com");
        this.token = this.AddRow(p, "Access token", this.Edit(ES_AUTOHSCROLL | ES_PASSWORD), FieldWidth);
        SendMessageW(this.token, EM_LIMITTEXT, 1024, 0);
        this.test = this.Button("Test connection", BS_PUSHBUTTON);
        this.forgetToken = this.Button("Forget saved token", BS_PUSHBUTTON);
        this.rows.Add(new Row(p, 0, this.test, (FieldWidth - 8) / 2, Extra: this.forgetToken, ExtraWidth: (FieldWidth - 8) / 2));
        this.testResult = this.Control("STATIC", "", SS_LEFT | SS_NOPREFIX, 0);
        this.rows.Add(new Row(p, 0, this.testResult, FieldWidth, Height: 52));
        this.refresh = this.AddSlider(p, "Check for new readings", AppSettings.MinRefreshSeconds, AppSettings.MaxRefreshSeconds, 30, FormatSeconds);

        // Alerts
        p = Page.Alerts;
        this.units = this.Combo(p, "Units", ["mmol/L", "mg/dL"], 120);
        this.urgentHigh = this.AddSpinner(p, "Urgent high");
        this.high = this.AddSpinner(p, "High");
        this.low = this.AddSpinner(p, "Low");
        this.urgentLow = this.AddSpinner(p, "Urgent low");
        this.staleWarning = this.AddSlider(p, "Warn when no data for", AppSettings.MinStaleWarningMinutes, AppSettings.MaxStaleWarningMinutes, 5, FormatMinutes);
        this.staleUrgent = this.AddSlider(p, "Urgent when no data for", AppSettings.MinStaleWarningMinutes + 5, AppSettings.MaxStaleUrgentMinutes, 5, FormatMinutes);
        this.soundAlarms = this.AddCheck(p, "Play a sound for urgent readings");

        // Appearance
        p = Page.Appearance;
        this.size = this.AddSlider(p, "Size", AppSettings.MinScale, AppSettings.MaxScale, 0.1, v => v.ToString("0.0", this.culture) + "×");
        this.opacity = this.AddSlider(p, "Opacity", AppSettings.MinOpacityPercent, 100, 1, v => v.ToString("0", this.culture) + " %");
        this.corners = this.AddSlider(p, "Corners", 0, AppSettings.MaxCornerRadiusPercent, 1, v => v switch
        {
            0 => "Square",
            AppSettings.MaxCornerRadiusPercent => "Round",
            _ => v.ToString("0", this.culture) + " %",
        });

        var fontLabels = new List<string>(installedFonts.Count + 2) { BuiltInFontLabel };
        foreach (var name in installedFonts)
        {
            fontLabels.Add(name);
            this.fontChoices.Add(name);
        }
        if (savedFont.Length > 0 && !this.fontChoices.Contains(savedFont, StringComparer.OrdinalIgnoreCase))
        {
            // Keep a saved font that isn't installed (any more) rather than quietly dropping it
            fontLabels.Add(savedFont + " (not found)");
            this.fontChoices.Add(savedFont);
        }
        this.fontList = this.Combo(p, "Font", fontLabels, FieldWidth);

        this.fontFile = this.Edit(0);
        SendMessageW(this.fontFile, EM_LIMITTEXT, 1024, 0);
        SendMessageString(this.fontFile, EM_SETCUEBANNER, 1, "Used instead of the list");
        this.browseFont = this.Button("Browse...", BS_PUSHBUTTON);
        this.rows.Add(new Row(p, this.Label("Or a font file"), this.fontFile, FieldWidth - 98, Extra: this.browseFont, ExtraWidth: 90));
        this.boldFont = this.Control("BUTTON", "Bold", BS_AUTOCHECKBOX | WS_TABSTOP, 0);
        this.fontStatus = this.Label("");
        this.rows.Add(new Row(p, 0, this.boldFont, 64, Extra: this.fontStatus, ExtraWidth: FieldWidth - 72));

        this.showDelta = this.AddCheck(p, "Show the change since the last reading");
        this.showAge = this.AddCheck(p, "Show how long ago the reading was taken");
        this.showGraph = this.AddCheck(p, "Show a graph of recent readings");
        this.graphHours = this.AddSlider(p, "Graph covers", AppSettings.MinGraphHours, AppSettings.MaxGraphHours, 1, v => v.ToString("0", this.culture) + " h");
        this.trayStyle = this.Combo(p, "Tray icon", ["Trend arrow", "Reading", "Coloured dot"], 160);

        // Window
        p = Page.Window;
        this.alwaysOnTop = this.AddCheck(p, "Always show on top of other windows");
        this.clickThrough = this.AddCheck(p, "Click-through (use the tray icon for the menu)");
        this.lockPosition = this.AddCheck(p, "Lock position and size");
        this.startWithWindows = this.AddCheck(p, "Start with Windows");

        this.save = this.Button("Save", BS_DEFPUSHBUTTON, IDOK);
        this.cancel = this.Button("Cancel", BS_PUSHBUTTON, IDCANCEL);
    }

    private void LoadValues(AppSettings s)
    {
        SetWindowTextW(this.url, s.NightscoutUrl);
        SendMessageString(this.token, EM_SETCUEBANNER, 1, this.hadToken ? "Saved: type a new one to replace it" : "Read-only token (role: readable)");
        EnableWindow(this.forgetToken, this.hadToken);
        SetSlider(this.refresh, s.RefreshSeconds);

        SendMessageW(this.units, CB_SETCURSEL, s.Units == GlucoseUnit.MmolL ? 0 : 1, 0);
        this.ShowThresholds(s.Thresholds, s.Units);
        SetSlider(this.staleWarning, s.StaleWarningMinutes);
        SetSlider(this.staleUrgent, s.StaleUrgentMinutes);
        SetCheck(this.soundAlarms, s.SoundAlarms);

        SetSlider(this.size, s.Scale);
        SetSlider(this.opacity, s.OpacityPercent);
        SetSlider(this.corners, s.CornerRadiusPercent);
        var fontIndex = this.fontChoices.FindIndex(name => string.Equals(name, s.FontName, StringComparison.OrdinalIgnoreCase));
        SendMessageW(this.fontList, CB_SETCURSEL, Math.Max(0, fontIndex), 0);
        SetWindowTextW(this.fontFile, s.FontFile);
        SetCheck(this.boldFont, s.BoldFont);
        SetCheck(this.showDelta, s.ShowDelta);
        SetCheck(this.showAge, s.ShowAge);
        SetCheck(this.showGraph, s.ShowGraph);
        SetSlider(this.graphHours, s.GraphHours);
        EnableWindow(this.graphHours.Bar, s.ShowGraph);
        SendMessageW(this.trayStyle, CB_SETCURSEL, (int)s.TrayIcon, 0);

        SetCheck(this.alwaysOnTop, s.AlwaysOnTop);
        SetCheck(this.clickThrough, s.ClickThrough);
        SetCheck(this.lockPosition, s.LockPosition);
        SetCheck(this.startWithWindows, this.startWithWindowsInitially);
    }

    private void ShowThresholds(RangeThresholds t, GlucoseUnit unit)
    {
        SetWindowTextW(this.urgentHigh, this.FormatGlucose(t.UrgentHighMgDl, unit));
        SetWindowTextW(this.high, this.FormatGlucose(t.HighMgDl, unit));
        SetWindowTextW(this.low, this.FormatGlucose(t.LowMgDl, unit));
        SetWindowTextW(this.urgentLow, this.FormatGlucose(t.UrgentLowMgDl, unit));
        foreach (var label in this.unitLabels)
        {
            SetWindowTextW(label, unit == GlucoseUnit.MmolL ? "mmol/L" : "mg/dL");
        }
    }

    private string FormatGlucose(double mgDl, GlucoseUnit unit) => unit == GlucoseUnit.MmolL
        ? GlucoseFormat.ToUnit(mgDl, unit).ToString("0.0", this.culture)
        : Math.Round(mgDl).ToString("0", this.culture);

    private void ShowPage(Page shown)
    {
        this.page = shown;
        foreach (var row in this.rows)
        {
            var visible = row.Page == shown ? SW_SHOW : SW_HIDE;
            foreach (var control in (ReadOnlySpan<nint>)[row.Label, row.Field, row.Extra, row.Spin])
            {
                if (control != 0)
                {
                    ShowWindow(control, visible);
                }
            }
        }
    }

    // ----- reacting to changes -----

    private void OnCommand(int id, int notification)
    {
        if (id == IDOK)
        {
            this.Save();
            return;
        }
        if (id == IDCANCEL)
        {
            this.Dispose();
            return;
        }

        if (notification == BN_CLICKED)
        {
            if (id == IdOf(this.test))
            {
                this.Test();
            }
            else if (id == IdOf(this.forgetToken))
            {
                this.removeToken = true;
                SetWindowTextW(this.token, "");
                SendMessageString(this.token, EM_SETCUEBANNER, 1, "Will be removed when you save");
                EnableWindow(this.forgetToken, false);
            }
            else if (id == IdOf(this.browseFont))
            {
                if (this.BrowseForFont(GetWindowText(this.fontFile).Trim()) is { } chosen)
                {
                    SetWindowTextW(this.fontFile, chosen);
                    this.Preview();
                }
            }
            else if (id == IdOf(this.showGraph))
            {
                EnableWindow(this.graphHours.Bar, GetCheck(this.showGraph));
                this.Preview();
            }
            else if (id == IdOf(this.boldFont) || id == IdOf(this.showDelta) || id == IdOf(this.showAge))
            {
                this.Preview();
            }
        }
        else if (notification == CBN_SELCHANGE)
        {
            if (id == IdOf(this.units))
            {
                var newUnit = SendMessageW(this.units, CB_GETCURSEL, 0, 0) == 0 ? GlucoseUnit.MmolL : GlucoseUnit.MgDl;
                if (newUnit != this.shownUnit && this.TryReadThresholds(this.shownUnit, out var current, out _))
                {
                    this.ShowThresholds(current, newUnit);
                }
                this.shownUnit = newUnit;
            }
            else if (id == IdOf(this.fontList))
            {
                SetWindowTextW(this.fontFile, ""); // picking from the list replaces a font file
                this.Preview();
            }
            else if (id == IdOf(this.trayStyle))
            {
                this.Preview();
            }
        }
        else if (notification == EN_KILLFOCUS && id == IdOf(this.fontFile) &&
            GetWindowText(this.fontFile).Trim() != this.previewedFontFile)
        {
            this.Preview(); // a typed or pasted path, once the user moves on
        }
    }

    private void OnSlider(nint bar)
    {
        var slider = this.sliders.Find(s => s.Bar == bar);
        if (slider is null)
        {
            return;
        }
        ShowSliderValue(slider);

        // "Urgent" must stay later than "warn"
        if (slider == this.staleWarning && Read(this.staleUrgent) <= Read(this.staleWarning))
        {
            SetSlider(this.staleUrgent, Read(this.staleWarning) + 5);
        }
        else if (slider == this.staleUrgent && Read(this.staleUrgent) <= Read(this.staleWarning))
        {
            SetSlider(this.staleWarning, Read(this.staleUrgent) - 5);
        }

        if (slider == this.size || slider == this.opacity || slider == this.corners || slider == this.graphHours)
        {
            this.Preview();
        }
    }

    /// <summary>A spinner arrow: steps the number by 0.1 mmol/L or 1 mg/dL.</summary>
    private void Spin(nint spinner, int delta)
    {
        if (!this.spinnerEdits.TryGetValue(spinner, out var edit) ||
            !double.TryParse(ReadNumber(edit), NumberStyles.Float, this.culture, out var value) || !double.IsFinite(value))
        {
            return;
        }
        var mgDl = GlucoseFormat.FromUnit(value, this.shownUnit) + (delta * (this.shownUnit == GlucoseUnit.MmolL ? GlucoseFormat.MgDlPerMmolL / 10 : 1));
        SetWindowTextW(edit, this.FormatGlucose(Math.Clamp(mgDl, 20, 600), this.shownUnit));
    }

    /// <summary>Shows the chosen look on the glance box without saving it.</summary>
    private void Preview()
    {
        var chosen = this.ReadAppearance(this.original.Clone());
        this.previewedFontFile = chosen.FontFile;
        var problem = chosen.FontFile.Length > 0 && !FontRules.IsAllowedFile(chosen.FontFile, out var fileError)
            ? fileError
            : null;
        problem ??= this.onPreview(chosen);
        SetWindowTextW(this.fontStatus, problem ?? "");
    }

    /// <summary>Copies the Appearance tab onto the given settings.</summary>
    private AppSettings ReadAppearance(AppSettings into)
    {
        // The box can also be resized by dragging; keep that exact size unless the slider moved
        var scale = Read(this.size);
        into.Scale = Math.Abs(scale - this.original.Scale) < 0.05 ? this.original.Scale : scale;
        into.OpacityPercent = (int)Read(this.opacity);
        into.CornerRadiusPercent = (int)Read(this.corners);
        var fontIndex = (int)SendMessageW(this.fontList, CB_GETCURSEL, 0, 0);
        into.FontName = fontIndex >= 0 && fontIndex < this.fontChoices.Count ? this.fontChoices[fontIndex] : "";
        into.FontFile = GetWindowText(this.fontFile).Trim();
        into.BoldFont = GetCheck(this.boldFont);
        into.ShowDelta = GetCheck(this.showDelta);
        into.ShowAge = GetCheck(this.showAge);
        into.ShowGraph = GetCheck(this.showGraph);
        into.GraphHours = (int)Read(this.graphHours);
        var style = (int)SendMessageW(this.trayStyle, CB_GETCURSEL, 0, 0);
        into.TrayIcon = Enum.IsDefined((TrayIconStyle)style) ? (TrayIconStyle)style : TrayIconStyle.Arrow;
        return into;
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
            this.Fail(Page.Connection, this.url, urlError);
            return;
        }
        if (!this.TryReadThresholds(this.shownUnit, out var thresholds, out var bad))
        {
            this.Fail(Page.Alerts, bad, "Enter a number here.");
            return;
        }
        if (!thresholds.IsValid || thresholds.UrgentLowMgDl < 20 || thresholds.UrgentHighMgDl > 600)
        {
            this.Fail(Page.Alerts, this.urgentHigh, "The limits must go up in order: urgent low, low, high, urgent high.");
            return;
        }

        var updated = this.ReadAppearance(this.original.Clone());
        if (updated.FontFile.Length > 0)
        {
            if (!FontRules.IsAllowedFile(updated.FontFile, out var fontError))
            {
                this.Fail(Page.Appearance, this.fontFile, fontError);
                return;
            }
            if (!File.Exists(updated.FontFile))
            {
                this.Fail(Page.Appearance, this.fontFile, "That font file doesn't exist.");
                return;
            }
        }
        updated.NightscoutUrl = site.AbsoluteUri;
        updated.RefreshSeconds = (int)Read(this.refresh);
        updated.Units = this.shownUnit;
        (updated.UrgentLowMgDl, updated.LowMgDl, updated.HighMgDl, updated.UrgentHighMgDl) =
            (thresholds.UrgentLowMgDl, thresholds.LowMgDl, thresholds.HighMgDl, thresholds.UrgentHighMgDl);
        updated.StaleWarningMinutes = (int)Read(this.staleWarning);
        updated.StaleUrgentMinutes = (int)Read(this.staleUrgent);
        updated.SoundAlarms = GetCheck(this.soundAlarms);
        updated.AlwaysOnTop = GetCheck(this.alwaysOnTop);
        updated.ClickThrough = GetCheck(this.clickThrough);
        updated.LockPosition = GetCheck(this.lockPosition);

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

    private void Fail(Page on, nint control, string message)
    {
        SendMessageW(this.tabs, TCM_SETCURSEL, (int)on, 0);
        this.ShowPage(on);
        MessageBoxW(this.Handle, message, AppInfo.Name, MB_OK | MB_ICONWARNING);
        SetFocus(control);
    }

    private static string FormatSeconds(double value)
    {
        var seconds = (int)value;
        return seconds < 60 ? $"{seconds} s"
            : seconds % 60 == 0 ? $"{seconds / 60} min"
            : $"{seconds / 60} min {seconds % 60} s";
    }

    private static string FormatMinutes(double value) => $"{(int)value} min";

    // ----- controls -----

    /// <summary>A slider whose positions are whole steps: value = position × step.</summary>
    private sealed record Slider(nint Bar, nint Value, double Step, Func<double, string> Format);

    private readonly record struct Row(
        Page Page, nint Label, nint Field, int FieldWidth, int Height = RowHeight,
        nint Extra = 0, int ExtraWidth = 0, bool FullWidth = false, nint Spin = 0, int ListHeight = 0);

    private nint AddRow(Page page, string label, nint field, int width)
    {
        this.rows.Add(new Row(page, this.Label(label), field, width));
        return field;
    }

    private nint AddCheck(Page page, string text)
    {
        var check = this.Control("BUTTON", text, BS_AUTOCHECKBOX | WS_TABSTOP, 0);
        this.rows.Add(new Row(page, 0, check, LabelWidth + FieldWidth, Height: 22, FullWidth: true));
        return check;
    }

    private nint Combo(Page page, string label, List<string> items, int width)
    {
        var labelControl = this.Label(label);
        var combo = this.Control("COMBOBOX", "", CBS_DROPDOWNLIST | WS_VSCROLL | WS_TABSTOP, 0);
        foreach (var item in items)
        {
            SendMessageString(combo, CB_ADDSTRING, 0, item);
        }
        // a drop-down list needs room for its list below the box
        this.rows.Add(new Row(page, labelControl, combo, width, ListHeight: Math.Min(320, 30 + (items.Count * 20))));
        return combo;
    }

    private Slider AddSlider(Page page, string label, double min, double max, double step, Func<double, string> format)
    {
        var labelControl = this.Label(label);
        var bar = this.Control("msctls_trackbar32", "", TBS_NOTICKS | WS_TABSTOP, 0);
        var low = (int)Math.Round(min / step);
        var high = (int)Math.Round(max / step);
        SendMessageW(bar, TBM_SETRANGEMIN, 0, low);
        SendMessageW(bar, TBM_SETRANGEMAX, 1, high);
        SendMessageW(bar, TBM_SETLINESIZE, 0, 1);
        SendMessageW(bar, TBM_SETPAGESIZE, 0, Math.Max(1, (high - low) / 10));
        var value = this.Label("");
        var slider = new Slider(bar, value, step, format);
        this.sliders.Add(slider);
        this.rows.Add(new Row(page, labelControl, bar, FieldWidth - ValueWidth - 4, Extra: value, ExtraWidth: ValueWidth));
        return slider;
    }

    private nint AddSpinner(Page page, string label)
    {
        var labelControl = this.Label(label);
        var edit = this.Edit(0);
        var spinner = this.Control("msctls_updown32", "", UDS_ALIGNRIGHT | UDS_ARROWKEYS | UDS_HOTTRACK, 0);
        SendMessageW(spinner, UDM_SETRANGE32, -100_000, 100_000); // the steps are ours (UDN_DELTAPOS)
        this.spinnerEdits[spinner] = edit;
        var unit = this.Label("");
        this.unitLabels.Add(unit);
        this.rows.Add(new Row(page, labelControl, edit, NumberWidth, Extra: unit, ExtraWidth: 60, Spin: spinner));
        return edit;
    }

    private static double Read(Slider slider) => Math.Round(SendMessageW(slider.Bar, TBM_GETPOS, 0, 0) * slider.Step, 2);

    private static void SetSlider(Slider slider, double value)
    {
        SendMessageW(slider.Bar, TBM_SETPOS, 1, (nint)Math.Round(value / slider.Step));
        ShowSliderValue(slider);
    }

    private static void ShowSliderValue(Slider slider) => SetWindowTextW(slider.Value, slider.Format(Read(slider)));

    private nint Label(string text) => this.Control("STATIC", text, SS_LEFT | SS_NOPREFIX, 0);

    private nint Edit(uint extraStyle) => this.Control("EDIT", "", ES_AUTOHSCROLL | WS_TABSTOP | extraStyle, WS_EX_CLIENTEDGE);

    private nint Button(string text, uint style, int id = 0) => this.Control("BUTTON", text, style | WS_TABSTOP, 0, id);

    private nint Control(string className, string text, uint style, uint exStyle, int id = 0)
    {
        if (id == 0)
        {
            id = this.nextId++;
        }
        return CreateWindowExW(exStyle, className, text, WS_CHILD | WS_VISIBLE | style, 0, 0, 0, 0, this.Handle, id, Instance, 0);
    }

    private static int IdOf(nint control) => (int)GetWindowLongPtrW(control, -12 /* GWLP_ID */);

    // ----- layout -----

    private void Layout(bool centre)
    {
        int S(int dip) => (int)Math.Round(dip * this.dpi / 96.0);

        if (this.font != 0)
        {
            Gdi32.DeleteObject(this.font);
        }
        this.font = Gdi32.CreateFontW(-S(12), 0, 0, 0, 400, 0, 0, 0, 1, 0, 0, 5, 0, "Segoe UI");

        // How tall the row of tab names is, at this DPI and font
        var tabWidth = (PagePadding * 2) + LabelWidth + FieldWidth;
        this.Place(this.tabs, Margin, Margin, tabWidth, 200, S);
        var display = new RECT { Right = S(tabWidth), Bottom = S(200) };
        SendMessageW(this.tabs, TCM_ADJUSTRECT, 0, (nint)(&display));
        var tabHeader = (int)Math.Ceiling(display.Top * 96.0 / this.dpi);

        var top = Margin + tabHeader + PagePadding;
        var left = Margin + PagePadding;
        var bottom = top;
        foreach (var group in this.rows.GroupBy(r => r.Page))
        {
            var y = top;
            foreach (var row in group)
            {
                if (row.Label != 0)
                {
                    this.Place(row.Label, left, y + 3, LabelWidth - 8, row.Height - 3, S);
                }
                var x = row.FullWidth ? left : left + LabelWidth;
                this.Place(row.Field, x, y, row.FieldWidth, row.ListHeight > 0 ? row.ListHeight : row.Height, S);
                if (row.Spin != 0)
                {
                    SendMessageW(row.Spin, WM_SETFONT, this.font, 0);
                    SendMessageW(row.Spin, UDM_SETBUDDY, row.Field, 0); // re-attaches to the box's new size
                }
                if (row.Extra != 0)
                {
                    var extraY = IsLabel(row.Extra) ? y + 3 : y;
                    this.Place(row.Extra, x + row.FieldWidth + 8, extraY, row.ExtraWidth, row.Height - (extraY - y), S);
                }
                y += row.Height + RowGap;
            }
            bottom = Math.Max(bottom, y - RowGap);
        }

        // The tab control is only the strip of tab names (and the line under it); the pages are
        // laid out on the window itself, so everything shares one plain background
        this.Place(this.tabs, Margin, Margin, tabWidth, tabHeader + 1, S);
        var tabHeight = bottom + PagePadding - Margin;

        var buttonsY = Margin + tabHeight + Margin;
        var right = Margin + tabWidth;
        this.Place(this.cancel, right - ButtonWidth, buttonsY, ButtonWidth, ButtonHeight, S);
        this.Place(this.save, right - (2 * ButtonWidth) - 8, buttonsY, ButtonWidth, ButtonHeight, S);

        var client = new RECT { Right = S(right + Margin), Bottom = S(buttonsY + ButtonHeight + Margin) };
        AdjustWindowRectExForDpi(ref client, Style, false, WS_EX_DLGMODALFRAME, this.dpi);
        if (centre)
        {
            var info = new MONITORINFO { CbSize = (uint)sizeof(MONITORINFO) };
            GetCursorPos(out var cursor);
            GetMonitorInfoW(MonitorFromPoint(cursor, MONITOR_DEFAULTTONEAREST), ref info);
            var work = info.RcWork;
            var x = work.Left + ((work.Width - client.Width) / 2);
            var y = work.Top + Math.Max(0, (work.Height - client.Height) / 2);
            SetWindowPos(this.Handle, 0, x, y, client.Width, client.Height, SWP_NOZORDER | SWP_NOACTIVATE);
        }
        else
        {
            SetWindowPos(this.Handle, 0, 0, 0, client.Width, client.Height, SWP_NOMOVE | SWP_NOZORDER | SWP_NOACTIVATE);
        }
    }

    private bool IsLabel(nint control) => control == this.fontStatus || this.unitLabels.Contains(control) || this.sliders.Exists(s => s.Value == control);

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
