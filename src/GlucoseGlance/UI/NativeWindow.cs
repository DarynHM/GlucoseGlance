using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using GlucoseGlance.Windows;

namespace GlucoseGlance.UI;

/// <summary>
/// A minimal Win32 window: registers a window class once and routes messages to the
/// instance's <see cref="WndProc"/>. All windows live on the UI thread.
/// </summary>
internal abstract unsafe class NativeWindow : IDisposable
{
    private static readonly Dictionary<nint, NativeWindow> Live = [];
    private static readonly HashSet<string> Registered = [];
    private static NativeWindow? creating;

    public nint Handle { get; private set; }

    public static nint Instance { get; } = Kernel32.GetModuleHandleW(null);

    public virtual void Dispose()
    {
        if (this.Handle != 0)
        {
            User32.DestroyWindow(this.Handle);
        }
        GC.SuppressFinalize(this);
    }

    protected static void RegisterClass(string className, nint background = 0)
    {
        if (!Registered.Add(className))
        {
            return;
        }
        var wc = new WNDCLASSEXW
        {
            CbSize = (uint)sizeof(WNDCLASSEXW),
            LpfnWndProc = (nint)(delegate* unmanaged[Stdcall]<nint, uint, nint, nint, nint>)&StaticWndProc,
            HInstance = Instance,
            HCursor = User32.LoadCursorW(0, User32.IDC_ARROW),
            HbrBackground = background,
            LpszClassName = Marshal.StringToHGlobalUni(className), // lives as long as the class
        };
        if (User32.RegisterClassExW(wc) == 0)
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        }
    }

    protected void CreateHandle(string className, string? title, uint style, uint exStyle, int x, int y, int width, int height, nint parent = 0)
    {
        creating = this;
        try
        {
            var hwnd = User32.CreateWindowExW(exStyle, className, title, style, x, y, width, height, parent, 0, Instance, 0);
            if (hwnd == 0)
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError());
            }
            this.Handle = hwnd;
        }
        finally
        {
            creating = null;
        }
    }

    protected virtual nint WndProc(uint msg, nint wParam, nint lParam) =>
        User32.DefWindowProcW(this.Handle, msg, wParam, lParam);

    protected virtual void OnDestroyed()
    {
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static nint StaticWndProc(nint hwnd, uint msg, nint wParam, nint lParam)
    {
        try
        {
            if (!Live.TryGetValue(hwnd, out var window))
            {
                if (creating is null)
                {
                    return User32.DefWindowProcW(hwnd, msg, wParam, lParam);
                }
                window = creating;
                window.Handle = hwnd;
                Live[hwnd] = window;
            }

            var result = window.WndProc(msg, wParam, lParam);
            if (msg == User32.WM_NCDESTROY)
            {
                Live.Remove(hwnd);
                window.Handle = 0;
                window.OnDestroyed();
            }
            return result;
        }
#pragma warning disable CA1031 // an exception must never escape into Windows' message dispatch
        catch (Exception ex)
#pragma warning restore CA1031
        {
            Log.Error("window message " + msg, ex);
            return User32.DefWindowProcW(hwnd, msg, wParam, lParam);
        }
    }
}
