using GlucoseGlance.Glucose;
using GlucoseGlance.Settings;
using GlucoseGlance.Windows;
using static GlucoseGlance.Windows.User32;

namespace GlucoseGlance.UI;

/// <summary>
/// The floating box: a borderless layered window showing the value and trend arrow.
/// Drag it to move it, drag an edge to resize it (unless locked). It never takes focus.
/// </summary>
internal sealed unsafe class GlanceWindow : NativeWindow
{
    private const string ClassName = "GlucoseGlance.Glance";

    private readonly Renderer renderer;
    private DisplayLayout? layout;
    private string text = "N/A";
    private Trend trend = Trend.Unknown;
    private uint color = Palette.Neutral;
    private double scale;
    private byte opacity;
    private bool locked;
    private uint dpi;

    private bool inSizeMove;
    private double sizingStartScale;
    private int sizingStartWidth;
    private int sizingStartHeight;

    public GlanceWindow(Renderer renderer, AppSettings settings)
    {
        this.renderer = renderer;
        this.scale = settings.Scale;
        this.opacity = ToAlpha(settings.OpacityPercent);
        this.locked = settings.LockPosition;

        RegisterClass(ClassName);
        var saved = SavedPosition(settings);
        var exStyle = WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE |
            (settings.AlwaysOnTop ? WS_EX_TOPMOST : 0) |
            (settings.ClickThrough ? WS_EX_TRANSPARENT : 0);
        this.CreateHandle(ClassName, AppInfo.Name, WS_POPUP, exStyle, saved?.X ?? 0, saved?.Y ?? 0, 1, 1);
        this.dpi = Math.Max(96u, GetDpiForWindow(this.Handle));

        this.layout = this.renderer.BuildLayout(this.text, this.trend, this.scale, this.dpi);
        var position = saved ?? DefaultPosition(this.layout.Width, this.layout.Height);
        this.renderer.Present(this.Handle, this.layout, this.color, this.opacity, position);
        ShowWindow(this.Handle, SW_SHOWNOACTIVATE);
    }

    /// <summary>Raised after the user finishes moving or resizing the box: (x, y, scale).</summary>
    public Action<int, int, double>? BoundsCommitted { get; set; }

    /// <summary>Raised on right-click, with the screen position for the menu.</summary>
    public Action<int, int>? ContextMenuRequested { get; set; }

    /// <summary>Gets first look at timer and application messages; returns true if it handled one.</summary>
    public Func<uint, nint, nint, bool>? MessageHook { get; set; }

    public override void Dispose()
    {
        base.Dispose();
        this.layout?.Dispose();
        this.layout = null;
    }

    /// <summary>
    /// The floating box is the app's main window: if Windows closes it (End task, sign-out),
    /// the app ends too instead of lingering without a window.
    /// </summary>
    protected override void OnDestroyed() => PostQuitMessage(0);

    public void Show(DisplayState state)
    {
        var newColor = Palette.ForTone(state.Tone);
        var textChanged = state.Text != this.text || state.Trend != this.trend;
        this.text = state.Text;
        this.trend = state.Trend;
        this.color = newColor;
        if (textChanged)
        {
            this.Relayout();
        }
        else
        {
            this.Present(null);
        }
    }

    public void ApplyOptions(AppSettings settings)
    {
        this.scale = settings.Scale;
        this.opacity = ToAlpha(settings.OpacityPercent);
        this.locked = settings.LockPosition;

        SetWindowPos(this.Handle, settings.AlwaysOnTop ? HWND_TOPMOST : HWND_NOTOPMOST, 0, 0, 0, 0,
            SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);

        var exStyle = (uint)GetWindowLongPtrW(this.Handle, GWL_EXSTYLE);
        exStyle = settings.ClickThrough ? exStyle | WS_EX_TRANSPARENT : exStyle & ~WS_EX_TRANSPARENT;
        SetWindowLongPtrW(this.Handle, GWL_EXSTYLE, (nint)exStyle);
        SetWindowPos(this.Handle, 0, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED);

        this.Relayout();
    }

    protected override nint WndProc(uint msg, nint wParam, nint lParam)
    {
        if (this.MessageHook?.Invoke(msg, wParam, lParam) == true)
        {
            return 0;
        }

        switch (msg)
        {
            case WM_NCHITTEST:
                return this.HitTest(LoWord(lParam), HiWord(lParam));

            case WM_NCLBUTTONDBLCLK:
                return 0; // a double-click on the "caption" must not maximise the box

            case WM_CONTEXTMENU:
                {
                    int x = LoWord(lParam), y = HiWord(lParam);
                    if (lParam == -1 && GetCursorPos(out var cursor))
                    {
                        (x, y) = (cursor.X, cursor.Y);
                    }
                    this.ContextMenuRequested?.Invoke(x, y);
                    return 0;
                }

            case WM_ENTERSIZEMOVE:
                {
                    this.inSizeMove = true;
                    this.sizingStartScale = this.scale;
                    GetWindowRect(this.Handle, out var rect);
                    (this.sizingStartWidth, this.sizingStartHeight) = (rect.Width, rect.Height);
                    break;
                }

            case WM_SIZING:
                this.OnSizing((int)wParam, (RECT*)lParam);
                return 1;

            case WM_WINDOWPOSCHANGED:
                if (this.inSizeMove)
                {
                    this.Present(null);
                }
                break;

            case WM_EXITSIZEMOVE:
                {
                    this.inSizeMove = false;
                    GetWindowRect(this.Handle, out var rect);
                    this.BoundsCommitted?.Invoke(rect.Left, rect.Top, this.scale);
                    break;
                }

            case WM_DPICHANGED:
                {
                    this.dpi = Math.Max(96u, (uint)LoWord(wParam));
                    var suggested = (RECT*)lParam;
                    this.RebuildLayout();
                    this.Present(new POINT(suggested->Left, suggested->Top));
                    return 0;
                }

            case WM_DISPLAYCHANGE:
                this.Relayout(); // keeps the box on screen when monitors change
                break;
        }
        return base.WndProc(msg, wParam, lParam);
    }

    private int HitTest(int x, int y)
    {
        if (this.locked)
        {
            return HTCLIENT;
        }
        GetWindowRect(this.Handle, out var rect);
        // Resize border: a fifth of the smaller side, 3-10 px (scaled), so the middle always stays draggable
        var grip = Math.Clamp(Math.Min(rect.Width, rect.Height) / 5, 3, (int)(10 * this.dpi / 96));
        var left = x < rect.Left + grip;
        var right = x >= rect.Right - grip;
        var top = y < rect.Top + grip;
        var bottom = y >= rect.Bottom - grip;
        return (top, bottom, left, right) switch
        {
            (true, _, true, _) => HTTOPLEFT,
            (true, _, _, true) => HTTOPRIGHT,
            (_, true, true, _) => HTBOTTOMLEFT,
            (_, true, _, true) => HTBOTTOMRIGHT,
            (_, _, true, _) => HTLEFT,
            (_, _, _, true) => HTRIGHT,
            (true, _, _, _) => HTTOP,
            (_, true, _, _) => HTBOTTOM,
            _ => HTCAPTION, // drag anywhere else to move
        };
    }

    /// <summary>Keeps the box's proportions while resizing and turns the new size into a scale.</summary>
    private void OnSizing(int edge, RECT* rect)
    {
        var horizontal = edge is WMSZ_LEFT or WMSZ_RIGHT;
        var ratio = horizontal
            ? (double)rect->Width / Math.Max(1, this.sizingStartWidth)
            : (double)rect->Height / Math.Max(1, this.sizingStartHeight);
        this.scale = Math.Clamp(this.sizingStartScale * ratio, AppSettings.MinScale, AppSettings.MaxScale);
        this.RebuildLayout();
        var size = this.layout!;

        // keep the edge opposite the one being dragged in place
        if (edge is WMSZ_LEFT or WMSZ_TOPLEFT or WMSZ_BOTTOMLEFT)
        {
            rect->Left = rect->Right - size.Width;
        }
        else
        {
            rect->Right = rect->Left + size.Width;
        }
        if (edge is WMSZ_TOP or WMSZ_TOPLEFT or WMSZ_TOPRIGHT)
        {
            rect->Top = rect->Bottom - size.Height;
        }
        else
        {
            rect->Bottom = rect->Top + size.Height;
        }
    }

    private void RebuildLayout()
    {
        var next = this.renderer.BuildLayout(this.text, this.trend, this.scale, this.dpi);
        this.layout?.Dispose();
        this.layout = next;
    }

    /// <summary>
    /// Rebuilds the layout and re-presents it. When the size changes the box grows towards the
    /// screen edge it's nearest to, so one parked in a right-hand corner doesn't run off screen,
    /// and it is always kept inside the monitor's work area.
    /// </summary>
    private void Relayout()
    {
        GetWindowRect(this.Handle, out var old);
        this.RebuildLayout();
        var size = this.layout!;
        var area = WorkArea(old);

        var left = old.Left;
        var top = old.Top;
        if (old.Left + (old.Width / 2) > area.Left + (area.Width / 2))
        {
            left = old.Right - size.Width;
        }
        if (old.Top + (old.Height / 2) > area.Top + (area.Height / 2))
        {
            top = old.Bottom - size.Height;
        }
        left = Math.Max(area.Left, Math.Min(left, area.Right - size.Width));
        top = Math.Max(area.Top, Math.Min(top, area.Bottom - size.Height));
        this.Present(new POINT(left, top));
    }

    private void Present(POINT? moveTo)
    {
        if (this.layout is not null)
        {
            this.renderer.Present(this.Handle, this.layout, this.color, this.opacity, moveTo);
        }
    }

    private static RECT WorkArea(RECT near)
    {
        var info = new MONITORINFO { CbSize = (uint)sizeof(MONITORINFO) };
        GetMonitorInfoW(MonitorFromRect(near, MONITOR_DEFAULTTONEAREST), ref info);
        return info.RcWork;
    }

    private static POINT DefaultPosition(int width, int height)
    {
        var info = new MONITORINFO { CbSize = (uint)sizeof(MONITORINFO) };
        GetMonitorInfoW(MonitorFromPoint(new POINT(0, 0), MONITOR_DEFAULTTOPRIMARY), ref info);
        var margin = 12;
        return new POINT(info.RcWork.Right - width - margin, info.RcWork.Bottom - height - margin);
    }

    /// <summary>The saved position, if it is still on a connected monitor.</summary>
    private static POINT? SavedPosition(AppSettings settings)
    {
        if (settings.WindowX is not int x || settings.WindowY is not int y)
        {
            return null;
        }
        var info = new MONITORINFO { CbSize = (uint)sizeof(MONITORINFO) };
        var monitor = MonitorFromPoint(new POINT(x, y), MONITOR_DEFAULTTONEAREST);
        if (!GetMonitorInfoW(monitor, ref info))
        {
            return null;
        }
        var work = info.RcWork;
        var visible = x >= work.Left - 20 && x < work.Right - 10 && y >= work.Top - 20 && y < work.Bottom - 10;
        return visible ? new POINT(x, y) : null;
    }

    private static byte ToAlpha(int percent) => (byte)Math.Round(Math.Clamp(percent, 0, 100) * 2.55);
}
