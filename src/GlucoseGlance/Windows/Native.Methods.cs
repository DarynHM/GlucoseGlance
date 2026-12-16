using System.Runtime.InteropServices;

namespace GlucoseGlance.Windows;

// Win32 functions, declared with source-generated marshalling (LibraryImport) so they work
// under Native AOT. Only what the app uses is declared.

internal static partial class User32
{
    private const string Dll = "user32.dll";

    public const uint WM_CREATE = 0x0001;
    public const uint WM_DESTROY = 0x0002;
    public const uint WM_SIZE = 0x0005;
    public const uint WM_CLOSE = 0x0010;
    public const uint WM_QUIT = 0x0012;
    public const uint WM_DISPLAYCHANGE = 0x007E;
    public const uint WM_NCDESTROY = 0x0082;
    public const uint WM_NCHITTEST = 0x0084;
    public const uint WM_NCLBUTTONDBLCLK = 0x00A3;
    public const uint WM_KEYDOWN = 0x0100;
    public const uint WM_COMMAND = 0x0111;
    public const uint WM_TIMER = 0x0113;
    public const uint WM_CTLCOLORSTATIC = 0x0138;
    public const uint WM_CONTEXTMENU = 0x007B;
    public const uint WM_WINDOWPOSCHANGED = 0x0047;
    public const uint WM_SETFONT = 0x0030;
    public const uint WM_LBUTTONUP = 0x0202;
    public const uint WM_RBUTTONUP = 0x0205;
    public const uint WM_SIZING = 0x0214;
    public const uint WM_ENTERSIZEMOVE = 0x0231;
    public const uint WM_EXITSIZEMOVE = 0x0232;
    public const uint WM_DPICHANGED = 0x02E0;
    public const uint WM_NOTIFY = 0x004E;
    public const uint WM_HSCROLL = 0x0114;
    public const uint WM_APP = 0x8000;

    public const uint WS_POPUP = 0x80000000;
    public const uint WS_CHILD = 0x40000000;
    public const uint WS_VISIBLE = 0x10000000;
    public const uint WS_CAPTION = 0x00C00000;
    public const uint WS_SYSMENU = 0x00080000;
    public const uint WS_MINIMIZEBOX = 0x00020000;
    public const uint WS_TABSTOP = 0x00010000;
    public const uint WS_GROUP = 0x00020000;
    public const uint WS_VSCROLL = 0x00200000;
    public const uint WS_BORDER = 0x00800000;
    public const uint WS_CLIPSIBLINGS = 0x04000000;
    public const uint WS_CLIPCHILDREN = 0x02000000;

    public const uint WS_EX_TOPMOST = 0x00000008;
    public const uint WS_EX_TRANSPARENT = 0x00000020;
    public const uint WS_EX_TOOLWINDOW = 0x00000080;
    public const uint WS_EX_CLIENTEDGE = 0x00000200;
    public const uint WS_EX_LAYERED = 0x00080000;
    public const uint WS_EX_NOACTIVATE = 0x08000000;
    public const uint WS_EX_DLGMODALFRAME = 0x00000001;

    public const int GWL_EXSTYLE = -20;

    public const int HTCLIENT = 1;
    public const int HTCAPTION = 2;
    public const int HTLEFT = 10;
    public const int HTRIGHT = 11;
    public const int HTTOP = 12;
    public const int HTTOPLEFT = 13;
    public const int HTTOPRIGHT = 14;
    public const int HTBOTTOM = 15;
    public const int HTBOTTOMLEFT = 16;
    public const int HTBOTTOMRIGHT = 17;

    public const int WMSZ_LEFT = 1;
    public const int WMSZ_RIGHT = 2;
    public const int WMSZ_TOP = 3;
    public const int WMSZ_TOPLEFT = 4;
    public const int WMSZ_TOPRIGHT = 5;
    public const int WMSZ_BOTTOM = 6;
    public const int WMSZ_BOTTOMLEFT = 7;
    public const int WMSZ_BOTTOMRIGHT = 8;

    public const int SW_HIDE = 0;
    public const int SW_SHOWNORMAL = 1;
    public const int SW_SHOWNOACTIVATE = 4;
    public const int SW_SHOW = 5;

    public const uint SWP_NOSIZE = 0x0001;
    public const uint SWP_NOMOVE = 0x0002;
    public const uint SWP_NOZORDER = 0x0004;
    public const uint SWP_NOACTIVATE = 0x0010;
    public const uint SWP_FRAMECHANGED = 0x0020;
    public static readonly nint HWND_TOPMOST = -1;
    public static readonly nint HWND_NOTOPMOST = -2;
    public static readonly nint HWND_BOTTOM = 1;

    public const uint ULW_ALPHA = 0x00000002;
    public const byte AC_SRC_ALPHA = 0x01;

    public const uint MONITOR_DEFAULTTONEAREST = 0x00000002;
    public const uint MONITOR_DEFAULTTOPRIMARY = 0x00000001;

    public const uint MF_STRING = 0x0000;
    public const uint MF_GRAYED = 0x0001;
    public const uint MF_SEPARATOR = 0x0800;
    public const uint TPM_RIGHTBUTTON = 0x0002;
    public const uint TPM_RETURNCMD = 0x0100;
    public const uint TPM_NONOTIFY = 0x0080;

    public const int IDC_ARROW = 32512;

    public const uint BS_PUSHBUTTON = 0x0000;
    public const uint BS_DEFPUSHBUTTON = 0x0001;
    public const uint BS_AUTOCHECKBOX = 0x0003;
    public const uint ES_AUTOHSCROLL = 0x0080;
    public const uint ES_PASSWORD = 0x0020;
    public const uint ES_NUMBER = 0x2000;
    public const uint SS_LEFT = 0x0000;
    public const uint SS_NOPREFIX = 0x0080;
    public const uint CBS_DROPDOWNLIST = 0x0003;

    public const uint BM_GETCHECK = 0x00F0;
    public const uint BM_SETCHECK = 0x00F1;
    public const uint CB_ADDSTRING = 0x0143;
    public const uint CB_GETCURSEL = 0x0147;
    public const uint CB_SETCURSEL = 0x014E;
    public const uint CB_FINDSTRINGEXACT = 0x0158;
    public const uint EM_SETCUEBANNER = 0x1501;
    public const uint EM_LIMITTEXT = 0x00C5;
    public const int BN_CLICKED = 0;
    public const int CBN_SELCHANGE = 1;
    public const int EN_KILLFOCUS = 0x0200;
    public const int VK_TAB = 0x09;
    public const int VK_SHIFT = 0x10;
    public const int VK_CONTROL = 0x11;
    public const int COLOR_WINDOW = 5;
    public const int COLOR_WINDOWTEXT = 8;
    public const int COLOR_GRAYTEXT = 17;

    // Common controls: tabs, sliders (trackbars) and spinners (up-down)
    public const uint TCM_GETCURSEL = 0x130B;
    public const uint TCM_SETCURSEL = 0x130C;
    public const uint TCM_ADJUSTRECT = 0x1328;
    public const uint TCM_INSERTITEMW = 0x133E;
    public const uint TCIF_TEXT = 0x0001;
    public const int TCN_SELCHANGE = -551;
    public const uint TBS_NOTICKS = 0x0010;
    public const uint TBM_GETPOS = 0x0400;
    public const uint TBM_SETPOS = 0x0405;
    public const uint TBM_SETRANGEMIN = 0x0407;
    public const uint TBM_SETRANGEMAX = 0x0408;
    public const uint TBM_SETPAGESIZE = 0x0415;
    public const uint TBM_SETLINESIZE = 0x0417;
    public const uint UDS_ALIGNRIGHT = 0x0004;
    public const uint UDS_ARROWKEYS = 0x0020;
    public const uint UDS_HOTTRACK = 0x0100;
    public const uint UDM_SETBUDDY = 0x0469;
    public const uint UDM_SETRANGE32 = 0x046F;
    public const int UDN_DELTAPOS = -722;
    public const int IDOK = 1;
    public const int IDCANCEL = 2;

    public const uint MB_OK = 0x0000;
    public const uint MB_ICONWARNING = 0x0030;
    public const uint MB_ICONINFORMATION = 0x0040;

    [LibraryImport(Dll, SetLastError = true)]
    public static partial ushort RegisterClassExW(in WNDCLASSEXW wndClass);

    [LibraryImport(Dll, SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    public static partial nint CreateWindowExW(
        uint exStyle, string className, string? windowName, uint style,
        int x, int y, int width, int height, nint parent, nint menu, nint instance, nint param);

    [LibraryImport(Dll)]
    public static partial nint DefWindowProcW(nint hwnd, uint msg, nint wParam, nint lParam);

    [LibraryImport(Dll, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool DestroyWindow(nint hwnd);

    [LibraryImport(Dll)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool ShowWindow(nint hwnd, int command);

    [LibraryImport(Dll)]
    public static partial int GetMessageW(out MSG msg, nint hwnd, uint filterMin, uint filterMax);

    [LibraryImport(Dll)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool TranslateMessage(in MSG msg);

    [LibraryImport(Dll)]
    public static partial nint DispatchMessageW(in MSG msg);

    [LibraryImport(Dll)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool IsDialogMessageW(nint dialog, ref MSG msg);

    [LibraryImport(Dll, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool PostMessageW(nint hwnd, uint msg, nint wParam, nint lParam);

    [LibraryImport(Dll)]
    public static partial nint SendMessageW(nint hwnd, uint msg, nint wParam, nint lParam);

    [LibraryImport(Dll, EntryPoint = "SendMessageW", StringMarshalling = StringMarshalling.Utf16)]
    public static partial nint SendMessageString(nint hwnd, uint msg, nint wParam, string lParam);

    [LibraryImport(Dll)]
    public static partial void PostQuitMessage(int exitCode);

    [LibraryImport(Dll, SetLastError = true)]
    public static partial nuint SetCoalescableTimer(nint hwnd, nuint id, uint elapse, nint timerProc, uint toleranceDelay);

    [LibraryImport(Dll)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool KillTimer(nint hwnd, nuint id);

    [LibraryImport(Dll, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static unsafe partial bool UpdateLayeredWindow(
        nint hwnd, nint hdcDst, POINT* pptDst, SIZE* psize, nint hdcSrc, POINT* pptSrc,
        uint crKey, BLENDFUNCTION* pblend, uint flags);

    [LibraryImport(Dll)]
    public static partial nint GetDC(nint hwnd);

    [LibraryImport(Dll)]
    public static partial int ReleaseDC(nint hwnd, nint hdc);

    [LibraryImport(Dll, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SetWindowPos(nint hwnd, nint insertAfter, int x, int y, int cx, int cy, uint flags);

    [LibraryImport(Dll, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetWindowRect(nint hwnd, out RECT rect);

    [LibraryImport(Dll, SetLastError = true)]
    public static partial nint GetWindowLongPtrW(nint hwnd, int index);

    [LibraryImport(Dll, SetLastError = true)]
    public static partial nint SetWindowLongPtrW(nint hwnd, int index, nint value);

    [LibraryImport(Dll)]
    public static partial uint GetDpiForWindow(nint hwnd);

    [LibraryImport(Dll)]
    public static partial uint GetDpiForSystem();

    [LibraryImport(Dll)]
    public static partial nint MonitorFromPoint(POINT pt, uint flags);

    [LibraryImport(Dll)]
    public static partial nint MonitorFromRect(in RECT rect, uint flags);

    [LibraryImport(Dll)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetMonitorInfoW(nint monitor, ref MONITORINFO info);

    [LibraryImport(Dll, SetLastError = true)]
    public static partial nint CreatePopupMenu();

    [LibraryImport(Dll, SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool AppendMenuW(nint menu, uint flags, nuint id, string? text);

    [LibraryImport(Dll)]
    public static partial int TrackPopupMenuEx(nint menu, uint flags, int x, int y, nint hwnd, nint tpm);

    [LibraryImport(Dll)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool DestroyMenu(nint menu);

    [LibraryImport(Dll)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SetForegroundWindow(nint hwnd);

    [LibraryImport(Dll)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetCursorPos(out POINT point);

    [LibraryImport(Dll, SetLastError = true)]
    public static partial nint CreateIconIndirect(in ICONINFO info);

    [LibraryImport(Dll)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool DestroyIcon(nint icon);

    [LibraryImport(Dll)]
    public static partial nint LoadCursorW(nint instance, nint cursorName);

    [LibraryImport(Dll, StringMarshalling = StringMarshalling.Utf16)]
    public static partial uint RegisterWindowMessageW(string name);

    [LibraryImport(Dll, StringMarshalling = StringMarshalling.Utf16)]
    public static partial int MessageBoxW(nint owner, string text, string caption, uint type);

    [LibraryImport(Dll, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool SetWindowTextW(nint hwnd, string text);

    [LibraryImport(Dll)]
    public static partial int GetWindowTextLengthW(nint hwnd);

    [LibraryImport(Dll)]
    public static unsafe partial int GetWindowTextW(nint hwnd, char* buffer, int maxCount);

    [LibraryImport(Dll)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool EnableWindow(nint hwnd, [MarshalAs(UnmanagedType.Bool)] bool enable);

    [LibraryImport(Dll)]
    public static partial nint SetFocus(nint hwnd);

    [LibraryImport(Dll)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool AdjustWindowRectExForDpi(ref RECT rect, uint style, [MarshalAs(UnmanagedType.Bool)] bool menu, uint exStyle, uint dpi);

    [LibraryImport(Dll)]
    public static partial int GetSystemMetricsForDpi(int index, uint dpi);

    [LibraryImport(Dll)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool IsWindowVisible(nint hwnd);

    [LibraryImport(Dll)]
    public static partial nint GetSysColorBrush(int index);

    [LibraryImport(Dll)]
    public static partial uint GetSysColor(int index);

    [LibraryImport(Dll)]
    public static partial short GetKeyState(int key);

    [LibraryImport(Dll)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool IsChild(nint parent, nint hwnd);

    public static string GetWindowText(nint hwnd)
    {
        var length = GetWindowTextLengthW(hwnd);
        if (length <= 0)
        {
            return "";
        }
        var buffer = new char[length + 1];
        unsafe
        {
            fixed (char* p = buffer)
            {
                var copied = GetWindowTextW(hwnd, p, buffer.Length);
                return new string(p, 0, copied);
            }
        }
    }

    public static short LoWord(nint value) => unchecked((short)(long)value);

    public static short HiWord(nint value) => unchecked((short)((long)value >> 16));
}

internal static partial class Gdi32
{
    private const string Dll = "gdi32.dll";

    [LibraryImport(Dll)]
    public static partial uint SetBkColor(nint hdc, uint color);

    [LibraryImport(Dll)]
    public static partial uint SetTextColor(nint hdc, uint color);

    public const uint DIB_RGB_COLORS = 0;
    public const uint BI_RGB = 0;

    [LibraryImport(Dll)]
    public static partial nint CreateCompatibleDC(nint hdc);

    [LibraryImport(Dll)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool DeleteDC(nint hdc);

    [LibraryImport(Dll)]
    public static partial nint SelectObject(nint hdc, nint obj);

    [LibraryImport(Dll)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool DeleteObject(nint obj);

    [LibraryImport(Dll, SetLastError = true)]
    public static partial nint CreateDIBSection(nint hdc, in BITMAPINFOHEADER info, uint usage, out nint bits, nint section, uint offset);

    [LibraryImport(Dll)]
    public static partial nint CreateBitmap(int width, int height, uint planes, uint bitCount, nint bits);

    [LibraryImport(Dll, StringMarshalling = StringMarshalling.Utf16)]
    public static partial nint CreateFontW(
        int height, int width, int escapement, int orientation, int weight,
        uint italic, uint underline, uint strikeOut, uint charSet, uint outPrecision,
        uint clipPrecision, uint quality, uint pitchAndFamily, string faceName);
}

internal static partial class Kernel32
{
    [LibraryImport("kernel32.dll", StringMarshalling = StringMarshalling.Utf16)]
    public static partial nint GetModuleHandleW(string? moduleName);

    [LibraryImport("kernel32.dll")]
    public static partial nint GetCurrentProcess();

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static unsafe partial bool SetProcessInformation(nint process, int infoClass, void* info, uint size);
}

internal static partial class Shell32
{
    public const uint NIM_ADD = 0;
    public const uint NIM_MODIFY = 1;
    public const uint NIM_DELETE = 2;
    public const uint NIM_SETVERSION = 4;
    public const uint NIF_MESSAGE = 0x01;
    public const uint NIF_ICON = 0x02;
    public const uint NIF_TIP = 0x04;
    public const uint NIF_SHOWTIP = 0x80;
    public const uint NOTIFYICON_VERSION_4 = 4;
    public const uint NIN_SELECT = 0x0400;
    public const uint NIN_KEYSELECT = 0x0401;

    [LibraryImport("shell32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool Shell_NotifyIconW(uint message, in NOTIFYICONDATAW data);

    [LibraryImport("shell32.dll", StringMarshalling = StringMarshalling.Utf16)]
    public static partial nint ShellExecuteW(nint hwnd, string? operation, string file, string? parameters, string? directory, int showCommand);
}

internal static partial class Winmm
{
    public const uint SND_ASYNC = 0x0001;
    public const uint SND_NODEFAULT = 0x0002;
    public const uint SND_ALIAS = 0x00010000;

    [LibraryImport("winmm.dll", StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool PlaySoundW(string? sound, nint module, uint flags);
}

internal static partial class Advapi32
{
    public const uint CRED_TYPE_GENERIC = 1;
    public const uint CRED_PERSIST_LOCAL_MACHINE = 2;
    public const int ERROR_NOT_FOUND = 1168;

    [LibraryImport("advapi32.dll", EntryPoint = "CredReadW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool CredRead(string target, uint type, uint flags, out nint credential);

    [LibraryImport("advapi32.dll", EntryPoint = "CredWriteW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool CredWrite(in CREDENTIALW credential, uint flags);

    [LibraryImport("advapi32.dll", EntryPoint = "CredDeleteW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool CredDelete(string target, uint type, uint flags);

    [LibraryImport("advapi32.dll")]
    public static partial void CredFree(nint buffer);
}

internal static partial class Comdlg32
{
    public const uint OFN_HIDEREADONLY = 0x00000004;
    public const uint OFN_NOCHANGEDIR = 0x00000008;
    public const uint OFN_PATHMUSTEXIST = 0x00000800;
    public const uint OFN_FILEMUSTEXIST = 0x00001000;
    public const uint OFN_NONETWORKBUTTON = 0x00020000;
    public const uint OFN_EXPLORER = 0x00080000;
    public const uint OFN_DONTADDTORECENT = 0x02000000;

    [LibraryImport("comdlg32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetOpenFileNameW(ref OPENFILENAMEW parameters);
}

internal static partial class Comctl32
{
    public const uint ICC_BAR_CLASSES = 0x0004;   // trackbar
    public const uint ICC_TAB_CLASSES = 0x0008;   // tab control
    public const uint ICC_UPDOWN_CLASS = 0x0010;  // up-down

    [LibraryImport("comctl32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool InitCommonControlsEx(in INITCOMMONCONTROLSEX init);
}
