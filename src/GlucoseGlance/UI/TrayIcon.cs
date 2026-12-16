using GlucoseGlance.Windows;
using static GlucoseGlance.Windows.Shell32;

namespace GlucoseGlance.UI;

/// <summary>The notification area icon: a coloured dot with the reading in its tooltip.</summary>
internal sealed unsafe class TrayIcon : IDisposable
{
    public const uint CallbackMessage = User32.WM_APP + 1;
    private const int SM_CXSMICON = 49;

    private readonly nint hwnd;
    private nint icon;
    private uint color;
    private string tooltip = AppInfo.Name;

    public TrayIcon(nint hwnd, uint color)
    {
        this.hwnd = hwnd;
        this.color = color;
        this.icon = CreateIcon(color);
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

    public void Update(uint newColor, string newTooltip)
    {
        if (newColor != this.color)
        {
            var previous = this.icon;
            this.icon = CreateIcon(newColor);
            this.color = newColor;
            this.tooltip = newTooltip;
            Shell_NotifyIconW(NIM_MODIFY, this.Data(NIF_ICON | NIF_TIP | NIF_SHOWTIP));
            User32.DestroyIcon(previous); // only after the shell has the new one
            return;
        }
        if (newTooltip != this.tooltip)
        {
            this.tooltip = newTooltip;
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

    private static nint CreateIcon(uint color)
    {
        var size = User32.GetSystemMetricsForDpi(SM_CXSMICON, User32.GetDpiForSystem());
        return Renderer.CreateDotIcon(color, Math.Max(16, size));
    }
}
