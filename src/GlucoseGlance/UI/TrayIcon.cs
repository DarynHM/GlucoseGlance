using GlucoseGlance.Glucose;
using GlucoseGlance.Settings;
using GlucoseGlance.Windows;
using static GlucoseGlance.Windows.Shell32;

namespace GlucoseGlance.UI;

/// <summary>
/// The notification area icon: the trend arrow, the value or a dot (as chosen in Settings), in
/// the reading's colour, with the details in its tooltip.
/// </summary>
internal sealed unsafe class TrayIcon : IDisposable
{
    public const uint CallbackMessage = User32.WM_APP + 1;
    private const int SM_CXSMICON = 49;

    private readonly nint hwnd;
    private readonly Renderer renderer;
    private nint icon;
    private string iconKey = "";
    private string tooltip = AppInfo.Name;

    public TrayIcon(nint hwnd, Renderer renderer, DisplayState state, TrayIconStyle style)
    {
        this.hwnd = hwnd;
        this.renderer = renderer;
        this.tooltip = state.Tooltip;
        this.icon = this.CreateIcon(state, style, out this.iconKey);
        this.Add();
    }

    /// <summary>Adds the icon again, e.g. after Explorer restarts.</summary>
    public void Add()
    {
        var data = this.Data(NIF_MESSAGE | NIF_ICON | NIF_TIP | NIF_SHOWTIP);
        Shell_NotifyIconW(NIM_ADD, data);
        data.UVersion = NOTIFYICON_VERSION_4;
        Shell_NotifyIconW(NIM_SETVERSION, data);
    }

    /// <summary>Redraws the icon only when what it shows has changed, and updates the tooltip.</summary>
    public void Update(DisplayState state, TrayIconStyle style)
    {
        var key = KeyFor(state, style, this.renderer.FontVersion);
        if (key != this.iconKey)
        {
            var previous = this.icon;
            this.icon = this.CreateIcon(state, style, out this.iconKey);
            this.tooltip = state.Tooltip;
            Shell_NotifyIconW(NIM_MODIFY, this.Data(NIF_ICON | NIF_TIP | NIF_SHOWTIP));
            User32.DestroyIcon(previous); // only after the shell has the new one
            return;
        }
        if (state.Tooltip != this.tooltip)
        {
            this.tooltip = state.Tooltip;
            Shell_NotifyIconW(NIM_MODIFY, this.Data(NIF_TIP | NIF_SHOWTIP));
        }
    }

    public void Dispose()
    {
        Shell_NotifyIconW(NIM_DELETE, this.Data(0));
        if (this.icon != 0)
        {
            User32.DestroyIcon(this.icon);
            this.icon = 0;
        }
    }

    private static string KeyFor(DisplayState state, TrayIconStyle style, int fontVersion) => style switch
    {
        TrayIconStyle.Value => $"{style}|{state.Tone}|{state.Text}|{fontVersion}",
        TrayIconStyle.Arrow => $"{style}|{state.Tone}|{state.Trend}",
        _ => $"{style}|{state.Tone}",
    };

    private nint CreateIcon(DisplayState state, TrayIconStyle style, out string key)
    {
        key = KeyFor(state, style, this.renderer.FontVersion);
        var size = User32.GetSystemMetricsForDpi(SM_CXSMICON, User32.GetDpiForSystem());
        return this.renderer.CreateTrayIcon(style, state, Math.Max(16, size));
    }

    private NOTIFYICONDATAW Data(uint flags)
    {
        var data = new NOTIFYICONDATAW
        {
            CbSize = (uint)sizeof(NOTIFYICONDATAW),
            HWnd = this.hwnd,
            UId = 1,
            UFlags = flags,
            UCallbackMessage = CallbackMessage,
            HIcon = this.icon,
        };
        var tip = this.tooltip.Length > 127 ? this.tooltip[..126] + "…" : this.tooltip;
        tip.AsSpan().CopyTo(new Span<char>(data.SzTip, 127));
        data.SzTip[tip.Length] = '\0';
        return data;
    }
}
