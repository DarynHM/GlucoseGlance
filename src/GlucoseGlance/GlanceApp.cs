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

    private readonly SettingsStore store = new();
    private readonly Worker worker = new();
    private readonly WinHttpTransport transport = new();
    private readonly Renderer renderer = new();

    private AppSettings settings = new();
    private GlanceWindow? window;
    private TrayIcon? tray;
    private SettingsWindow? settingsWindow;
    private NightscoutClient? client;
    private GlucoseReading? latest;
    private string? lastError;
    private bool refreshing;
    private DateTimeOffset snoozedUntil;
    private uint taskbarCreatedMessage;
    private bool disposed;

    public int Run()
    {
        EnableEfficiencyMode();
        this.settings = this.store.Load();
        this.ApplyFont();

        this.window = new GlanceWindow(this.renderer, this.settings)
        {
            MessageHook = this.OnMessage,
            ContextMenuRequested = this.ShowMenu,
            BoundsCommitted = this.OnBoundsCommitted,
        };
        UiThread.Initialize(this.window.Handle);
        this.taskbarCreatedMessage = RegisterWindowMessageW("TaskbarCreated");
        this.tray = new TrayIcon(this.window.Handle, Palette.Neutral);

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
            if (this.settingsWindow is { Handle: not 0 } dialog && IsDialogMessageW(dialog.Handle, ref msg))
            {
                continue; // Tab, Enter and Esc in the settings window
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
        this.worker.Post(() =>
        {
            GlucoseReading? reading = null;
            string? error = null;
            try
            {
                reading = current.GetLatestReading();
                if (reading is null)
                {
                    error = "Nightscout has no readings yet";
                }
            }
            catch (NightscoutException ex)
            {
                error = ex.Message;
            }
            UiThread.Post(() => this.OnRefreshed(current, reading, error));
        });
    }

    private void OnRefreshed(NightscoutClient from, GlucoseReading? reading, string? error)
    {
        this.refreshing = false;
        if (from != this.client)
        {
            return; // settings changed while this request was running
        }
        if (reading is not null)
        {
            this.latest = reading;
        }
        this.lastError = error;
        this.UpdateDisplay(fromRefresh: true);
    }

    private void UpdateDisplay(bool fromRefresh)
    {
        var state = this.client is null
            ? DisplayState.NotConfigured
            : DisplayStateBuilder.Build(this.latest, this.lastError, this.settings.DisplayOptions, DateTimeOffset.UtcNow, AppInfo.Numbers);

        this.window?.Show(state);
        this.tray?.Update(Palette.ForTone(state.Tone), state.Tooltip);

        if (fromRefresh && state.IsUrgent && this.settings.SoundAlarms && DateTimeOffset.UtcNow >= this.snoozedUntil)
        {
            Winmm.PlaySoundW("SystemHand", 0, Winmm.SND_ALIAS | Winmm.SND_ASYNC);
        }
    }

    private void ShowMenu(int x, int y)
    {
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
            if (DateTimeOffset.UtcNow < this.snoozedUntil)
            {
                Item(Command.ResumeAlarms, $"Resume alarms (snoozed until {this.snoozedUntil.ToLocalTime():t})");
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
            this.Execute(chosen);
        }
        finally
        {
            DestroyMenu(menu);
        }
    }

    private void Execute(Command command)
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
                this.snoozedUntil = DateTimeOffset.UtcNow.AddMinutes(30);
                break;
            case Command.Snooze120:
                this.snoozedUntil = DateTimeOffset.UtcNow.AddHours(2);
                break;
            case Command.ResumeAlarms:
                this.snoozedUntil = default;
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
            () => this.settingsWindow = null);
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
        var fontChanged = result.Settings.FontName != this.settings.FontName ||
            result.Settings.FontFile != this.settings.FontFile ||
            result.Settings.BoldFont != this.settings.BoldFont;
        result.Settings.WindowX = this.settings.WindowX;
        result.Settings.WindowY = this.settings.WindowY;
        this.settings = result.Settings;
        this.SaveSettings();

        if (urlChanged || tokenChanged || this.client is null)
        {
            this.CreateClient();
        }
        if (fontChanged && this.ApplyFont() is { } problem)
        {
            MessageBoxW(0, "That font can't be used, so the built-in font is shown instead.\n\n" + problem, AppInfo.Name, MB_OK | MB_ICONWARNING);
        }
        this.window!.ApplyOptions(this.settings);
        this.StartTimers();
        this.UpdateDisplay(fromRefresh: false);
        this.RequestRefresh();
    }

    /// <summary>Switches to the chosen font; returns (and logs) why it couldn't be used, if so.</summary>
    private string? ApplyFont()
    {
        var problem = this.renderer.SetFont(this.settings.FontName, this.settings.FontFile, this.settings.BoldFont);
        if (problem is not null)
        {
            Log.Error("loading the display font", new InvalidOperationException(problem));
        }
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
