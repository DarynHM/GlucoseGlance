using GlucoseGlance.Glucose;
using GlucoseGlance.Nightscout;
using GlucoseGlance.Settings;
using GlucoseGlance.UI;
using GlucoseGlance.Windows;
using static GlucoseGlance.Windows.User32;

namespace GlucoseGlance;

/// <summary>
/// Runs the app: owns the floating window, tray icon, timers and the Nightscout connection.
/// Everything here runs on the UI thread; network calls go to <see cref="Worker"/>.
/// </summary>
internal sealed unsafe class GlanceApp : IDisposable
{
    private const nuint RefreshTimer = 1;
    private const nuint AgeTimer = 2;
    private const int ProcessPowerThrottling = 4;

    private enum Command
    {
        Settings = 1,
        OpenSite,
        RefreshNow,
        Snooze30,
        Snooze120,
        ResumeAlarms,
        ToggleLock,
        Exit,
    }

    private readonly SettingsStore store = new(AppInfo.SettingsDirectory);
    private readonly Worker worker = new();
    private readonly WinHttpTransport transport = new();
    private readonly Renderer renderer = new();

    private AppSettings settings = new();
    private GlanceWindow? window;
    private TrayIcon? tray;
    private SettingsWindow? settingsWindow;
    private NightscoutClient? client;
    private GlucoseReading? latest;
    private IReadOnlyList<GlucosePoint> history = [];
    private string? lastError;

    private int fetchedHours; // the graph window the last successful refresh downloaded

    // Appearance being tried out in the open settings window; null when not previewing
    private AppSettings? preview;
    private (string Name, string File, bool Bold) appliedFont;
    private string? appliedFontProblem;
    private bool refreshing;
    private readonly AlarmSnooze snooze = new();
    private bool urgentLowShown;
    private uint taskbarCreatedMessage;
    private bool disposed;

    public int Run()
    {
        EnableEfficiencyMode();
        this.settings = this.store.Load();
        _ = this.ApplyFont(this.settings);

        this.window = new GlanceWindow(this.renderer, this.settings)
        {
            MessageHook = this.OnMessage,
            ContextMenuRequested = this.ShowMenu,
            BoundsCommitted = this.OnBoundsCommitted,
        };
        UiThread.Initialize(this.window.Handle);
        this.taskbarCreatedMessage = RegisterWindowMessageW("TaskbarCreated");
        this.tray = new TrayIcon(this.window.Handle, this.renderer, DisplayState.NotConfigured, this.settings.TrayIcon);

        this.CreateClient();
        this.UpdateDisplay(fromRefresh: false);
        this.StartTimers();
        if (this.client is null)
        {
            this.OpenSettings();
        }
        else
        {
            this.RequestRefresh();
        }

        while (GetMessageW(out var msg, 0, 0, 0) > 0)
        {
            if (this.settingsWindow is { Handle: not 0 } dialog &&
                (dialog.PreTranslate(msg) || IsDialogMessageW(dialog.Handle, ref msg)))
            {
                continue; // Ctrl+Tab, Tab, Enter and Esc in the settings window
            }
            TranslateMessage(msg);
            DispatchMessageW(msg);
        }
        return 0;
    }

    public void Dispose()
    {
        if (this.disposed)
        {
            return;
        }
        this.disposed = true;
        this.settingsWindow?.Dispose();
        this.tray?.Dispose();
        this.window?.Dispose();
        this.worker.Dispose();
        this.transport.Dispose();
        this.renderer.Dispose();
    }

    /// <summary>
    /// Asks Windows to run this process in its power-saving "efficiency mode" (EcoQoS): it only
    /// wakes up briefly once a minute, so it doesn't need full CPU speed.
    /// </summary>
    private static void EnableEfficiencyMode()
    {
        var state = new PROCESS_POWER_THROTTLING_STATE { Version = 1, ControlMask = 1, StateMask = 1 };
        Kernel32.SetProcessInformation(Kernel32.GetCurrentProcess(), ProcessPowerThrottling, &state, (uint)sizeof(PROCESS_POWER_THROTTLING_STATE));
    }

    private bool OnMessage(uint msg, nint wParam, nint lParam)
    {
        switch (msg)
        {
            case WM_TIMER when (nuint)wParam == RefreshTimer:
                this.RequestRefresh();
                return true;

            case WM_TIMER when (nuint)wParam == AgeTimer:
                this.UpdateDisplay(fromRefresh: false); // ages the reading and catches stale data
                return true;

            case UiThread.InvokeMessage:
                UiThread.RunPending();
                return true;

            case TrayIcon.CallbackMessage:
                {
                    var trayEvent = (uint)LoWord(lParam);
                    if (trayEvent is WM_CONTEXTMENU or Shell32.NIN_SELECT or Shell32.NIN_KEYSELECT)
                    {
                        this.ShowMenu(LoWord(wParam), HiWord(wParam));
                    }
                    return true;
                }
        }
        if (msg == this.taskbarCreatedMessage && msg != 0)
        {
            this.tray?.Add(); // Explorer restarted
            return true;
        }
        return false;
    }

    private void StartTimers()
    {
        var hwnd = this.window!.Handle;
        // Coalescable timers let Windows batch our wake-ups with others to save power.
        SetCoalescableTimer(hwnd, RefreshTimer, (uint)this.settings.RefreshSeconds * 1000, 0, 5_000);
        SetCoalescableTimer(hwnd, AgeTimer, 60_000, 0, 10_000);
    }

    private void CreateClient()
    {
        this.client = null;
        this.latest = null;
        this.history = [];
        this.lastError = null;
        if (!NightscoutUrl.TryParse(this.settings.NightscoutUrl, out var site, out _))
        {
            return;
        }
        string? token = null;
        try
        {
            token = CredentialStore.ReadToken();
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            Log.Error("reading the access token", ex);
            this.lastError = "couldn't read the saved access token";
        }
        this.client = new NightscoutClient(this.transport, site, token);
    }

    private void RequestRefresh()
    {
        if (this.client is not { } current || this.refreshing)
        {
            return;
        }
        this.refreshing = true;
        // History is only downloaded while the graph is shown; otherwise just the last two readings
        var hours = this.WantedHours;
        var window = TimeSpan.FromHours(hours);
        this.worker.Post(() =>
        {
            GlucoseSnapshot? snapshot = null;
            string? error = null;
            try
            {
                snapshot = current.GetSnapshot(window);
                if (snapshot.Latest is null)
                {
                    error = "Nightscout has no readings yet";
                }
            }
            catch (NightscoutException ex)
            {
                error = ex.Message;
            }
            UiThread.Post(() => this.OnRefreshed(current, snapshot, error, hours));
        });
    }

    private void OnRefreshed(NightscoutClient from, GlucoseSnapshot? snapshot, string? error, int hours)
    {
        this.refreshing = false;
        if (from != this.client)
        {
            return; // settings changed while this request was running
        }
        if (snapshot is not null)
        {
            this.latest = snapshot.Latest ?? this.latest;
            this.history = snapshot.History;
        }
        this.lastError = error;
        this.UpdateDisplay(fromRefresh: true);
        if (error is null)
        {
            this.fetchedHours = hours;
            if (this.WantedHours > hours)
            {
                this.RequestRefresh(); // the graph was turned on or widened while this one ran
            }
        }
    }

    /// <summary>Hours of history the graph needs; 0 when it's hidden.</summary>
    private int WantedHours => this.Shown.ShowGraph ? this.Shown.GraphHours : 0;

    /// <summary>The settings being shown: the preview while one is running, else the saved ones.</summary>
    private AppSettings Shown => this.preview ?? this.settings;

    private void UpdateDisplay(bool fromRefresh)
    {
        var shown = this.Shown;
        var state = this.client is null
            ? DisplayState.NotConfigured
            : DisplayStateBuilder.Build(this.latest, this.lastError, shown.DisplayOptions, DateTimeOffset.UtcNow, AppInfo.Numbers, this.history);

        this.window?.Show(state);
        this.tray?.Update(state, shown.TrayIcon);
        this.urgentLowShown = state.IsUrgentLow;

        if (fromRefresh && this.settings.SoundAlarms && this.snooze.ShouldSound(state, DateTimeOffset.UtcNow))
        {
            Winmm.PlaySoundW("SystemHand", 0, Winmm.SND_ALIAS | Winmm.SND_ASYNC);
        }
    }

    private void ShowMenu(int x, int y)
    {
        // Readings can change while the menu is open: a snooze is for what showed when it opened
        var urgentLow = this.urgentLowShown;
        var menu = CreatePopupMenu();
        try
        {
            void Item(Command id, string text, bool enabled = true, bool isChecked = false) =>
                AppendMenuW(menu, MF_STRING | (enabled ? 0 : MF_GRAYED) | (isChecked ? 0x0008u : 0), (nuint)id, text);
            void Separator() => AppendMenuW(menu, MF_SEPARATOR, 0, null);

            Item(Command.Settings, "Settings...");
            Item(Command.OpenSite, "Open Nightscout", this.client is not null);
            Item(Command.RefreshNow, "Refresh now", this.client is not null);
            Separator();
            if (this.snooze.IsActive(DateTimeOffset.UtcNow))
            {
                Item(Command.ResumeAlarms, $"Resume alarms (snoozed until {this.snooze.Until.ToLocalTime():t})");
            }
            else
            {
                Item(Command.Snooze30, "Snooze alarms for 30 minutes", this.settings.SoundAlarms);
                Item(Command.Snooze120, "Snooze alarms for 2 hours", this.settings.SoundAlarms);
            }
            Item(Command.ToggleLock, "Lock position", isChecked: this.settings.LockPosition);
            Separator();
            Item(Command.Exit, "Exit");

            var hwnd = this.window!.Handle;
            SetForegroundWindow(hwnd); // so the menu closes when you click elsewhere
            var chosen = (Command)TrackPopupMenuEx(menu, TPM_RETURNCMD | TPM_RIGHTBUTTON | TPM_NONOTIFY, x, y, hwnd, 0);
            PostMessageW(hwnd, 0, 0, 0);
            this.Execute(chosen, urgentLow);
        }
        finally
        {
            DestroyMenu(menu);
        }
    }

    private void Execute(Command command, bool urgentLow)
    {
        switch (command)
        {
            case Command.Settings:
                this.OpenSettings();
                break;
            case Command.OpenSite when this.client is not null:
                // Only ever a validated https (or local http) address from settings
                Shell32.ShellExecuteW(0, "open", this.client.SiteUri.AbsoluteUri, null, null, SW_SHOWNORMAL);
                break;
            case Command.RefreshNow:
                this.RequestRefresh();
                break;
            case Command.Snooze30:
                this.snooze.Start(TimeSpan.FromMinutes(30), urgentLow, DateTimeOffset.UtcNow);
                break;
            case Command.Snooze120:
                this.snooze.Start(TimeSpan.FromHours(2), urgentLow, DateTimeOffset.UtcNow);
                break;
            case Command.ResumeAlarms:
                this.snooze.Cancel();
                break;
            case Command.ToggleLock:
                this.settings.LockPosition = !this.settings.LockPosition;
                this.SaveSettings();
                this.window!.ApplyOptions(this.settings);
                break;
            case Command.Exit:
                PostQuitMessage(0); // Main disposes everything once the message loop ends
                break;
        }
    }

    private void OpenSettings()
    {
        if (this.settingsWindow is not null)
        {
            this.settingsWindow.BringToFront();
            return;
        }
        bool hasToken;
        try
        {
            hasToken = CredentialStore.ReadToken() is not null;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            hasToken = false;
        }
        this.settingsWindow = new SettingsWindow(
            this.settings,
            hasToken,
            Renderer.InstalledFontNames(), // read only while the window is open
            this.ApplySettings,
            this.TestConnection,
            this.Preview,
            this.OnSettingsClosed);
    }

    /// <summary>
    /// Shows the appearance chosen in the open settings window straight away, without saving it.
    /// Returns why the chosen font can't be used, if so.
    /// </summary>
    private string? Preview(AppSettings chosen)
    {
        var shown = this.settings.Clone();
        shown.Scale = chosen.Scale;
        shown.OpacityPercent = chosen.OpacityPercent;
        shown.CornerRadiusPercent = chosen.CornerRadiusPercent;
        shown.FontName = chosen.FontName;
        shown.FontFile = chosen.FontFile;
        shown.BoldFont = chosen.BoldFont;
        shown.ShowDelta = chosen.ShowDelta;
        shown.ShowAge = chosen.ShowAge;
        shown.ShowGraph = chosen.ShowGraph;
        shown.GraphHours = chosen.GraphHours;
        shown.TrayIcon = chosen.TrayIcon;
        this.preview = shown.Normalize();

        _ = this.ApplyFont(this.preview); // only reloads when the font itself changed
        this.window!.ApplyOptions(this.preview);
        this.UpdateDisplay(fromRefresh: false);
        if (this.WantedHours > this.fetchedHours)
        {
            this.RequestRefresh(); // fetch the history the graph now needs
        }
        return this.appliedFontProblem;
    }

    private void OnSettingsClosed()
    {
        this.settingsWindow = null;
        if (this.preview is null)
        {
            return;
        }
        // Closed without saving: go back to the saved look
        this.preview = null;
        _ = this.ApplyFont(this.settings);
        this.window!.ApplyOptions(this.settings);
        this.UpdateDisplay(fromRefresh: false);
    }

    private void ApplySettings(SettingsResult result)
    {
        var tokenChanged = false;
        try
        {
            if (result.NewToken is not null)
            {
                CredentialStore.WriteToken(result.NewToken);
                tokenChanged = true;
            }
            else if (result.RemoveToken)
            {
                CredentialStore.DeleteToken();
                tokenChanged = true;
            }
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or ArgumentException)
        {
            Log.Error("saving the access token", ex);
            MessageBoxW(0, "The access token couldn't be saved in Windows Credential Manager.", AppInfo.Name, MB_OK | MB_ICONWARNING);
        }

        if (result.StartWithWindows != StartupRegistration.IsEnabled())
        {
            try
            {
                StartupRegistration.SetEnabled(result.StartWithWindows);
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
            {
                Log.Error("changing Start with Windows", ex);
                MessageBoxW(0, "Start with Windows couldn't be changed.", AppInfo.Name, MB_OK | MB_ICONWARNING);
            }
        }

        var urlChanged = result.Settings.NightscoutUrl != this.settings.NightscoutUrl;
        result.Settings.WindowX = this.settings.WindowX;
        result.Settings.WindowY = this.settings.WindowY;
        this.settings = result.Settings;
        this.preview = null;
        this.SaveSettings();

        if (urlChanged || tokenChanged || this.client is null)
        {
            this.CreateClient();
        }
        // The settings window already showed any font problem next to the font
        _ = this.ApplyFont(this.settings);
        this.window!.ApplyOptions(this.settings);
        this.StartTimers();
        this.UpdateDisplay(fromRefresh: false);
        this.RequestRefresh();
    }

    /// <summary>
    /// Switches to the given settings' font unless it's already in use; returns (and logs) why
    /// it couldn't be used, if so. Never throws: a font must not stop the app from starting.
    /// </summary>
    private string? ApplyFont(AppSettings from)
    {
        var wanted = (from.FontName, from.FontFile, from.BoldFont);
        if (wanted == this.appliedFont && this.renderer.FontVersion > 0)
        {
            return this.appliedFontProblem;
        }
        string? problem;
        try
        {
            problem = this.renderer.SetFont(from.FontName, from.FontFile, from.BoldFont);
        }
#pragma warning disable CA1031 // any failure falls back to the built-in font
        catch (Exception ex) when (ex is not OutOfMemoryException)
#pragma warning restore CA1031
        {
            Log.Error("loading the display font", ex);
            _ = this.renderer.SetFont("", "", false);
            problem = "Windows couldn't load that font.";
        }
        if (problem is not null)
        {
            Log.Error("loading the display font", new InvalidOperationException(problem));
        }
        this.appliedFont = wanted;
        this.appliedFontProblem = problem;
        return problem;
    }

    private void TestConnection(Uri site, string? typedToken, Action<string> done)
    {
        string? token = typedToken;
        if (token is null)
        {
            try
            {
                token = CredentialStore.ReadToken();
            }
            catch (System.ComponentModel.Win32Exception)
            {
                token = null;
            }
        }
        var options = this.settings.DisplayOptions;
        var test = new NightscoutClient(this.transport, site, token);
        this.worker.Post(() =>
        {
            string message;
            try
            {
                var reading = test.GetLatestReading();
                message = reading is null
                    ? "Connected, but Nightscout has no readings yet."
                    : "Connected. Latest: " + DisplayStateBuilder.Build(reading, null, options, DateTimeOffset.UtcNow, AppInfo.Numbers).Tooltip;
                if (test.TokenHasAdminRights)
                {
                    message += "\nThis token has admin rights. For safety, create one with only the \"readable\" role.";
                }
            }
            catch (NightscoutException ex)
            {
                message = ex.Message;
            }
            UiThread.Post(() => done(message));
        });
    }

    private void OnBoundsCommitted(int x, int y, double scale)
    {
        this.settings.WindowX = x;
        this.settings.WindowY = y;
        this.settings.Scale = Math.Round(scale, 2);
        this.SaveSettings();
    }

    private void SaveSettings()
    {
        try
        {
            this.store.Save(this.settings);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Error("saving settings", ex);
        }
    }
}
