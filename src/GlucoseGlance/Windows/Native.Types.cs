using System.Runtime.InteropServices;

namespace GlucoseGlance.Windows;

// Win32 structures, laid out exactly as in the Windows SDK headers.

[StructLayout(LayoutKind.Sequential)]
internal struct POINT
{
    public int X;
    public int Y;

    public POINT(int x, int y)
    {
        this.X = x;
        this.Y = y;
    }
}

[StructLayout(LayoutKind.Sequential)]
internal struct SIZE
{
    public int Cx;
    public int Cy;
}

[StructLayout(LayoutKind.Sequential)]
internal struct RECT
{
    public int Left;
    public int Top;
    public int Right;
    public int Bottom;

    public readonly int Width => this.Right - this.Left;

    public readonly int Height => this.Bottom - this.Top;
}

[StructLayout(LayoutKind.Sequential)]
internal struct MSG
{
    public nint Hwnd;
    public uint Message;
    public nint WParam;
    public nint LParam;
    public uint Time;
    public POINT Pt;
    public uint LPrivate;
}

[StructLayout(LayoutKind.Sequential)]
internal struct WNDCLASSEXW
{
    public uint CbSize;
    public uint Style;
    public nint LpfnWndProc;
    public int CbClsExtra;
    public int CbWndExtra;
    public nint HInstance;
    public nint HIcon;
    public nint HCursor;
    public nint HbrBackground;
    public nint LpszMenuName;
    public nint LpszClassName;
    public nint HIconSm;
}

[StructLayout(LayoutKind.Sequential)]
internal struct BLENDFUNCTION
{
    public byte BlendOp;
    public byte BlendFlags;
    public byte SourceConstantAlpha;
    public byte AlphaFormat;
}

[StructLayout(LayoutKind.Sequential)]
internal struct BITMAPINFOHEADER
{
    public uint BiSize;
    public int BiWidth;
    public int BiHeight;
    public ushort BiPlanes;
    public ushort BiBitCount;
    public uint BiCompression;
    public uint BiSizeImage;
    public int BiXPelsPerMeter;
    public int BiYPelsPerMeter;
    public uint BiClrUsed;
    public uint BiClrImportant;
}

[StructLayout(LayoutKind.Sequential)]
internal struct ICONINFO
{
    public int FIcon;
    public uint XHotspot;
    public uint YHotspot;
    public nint HbmMask;
    public nint HbmColor;
}

[StructLayout(LayoutKind.Sequential)]
internal struct MONITORINFO
{
    public uint CbSize;
    public RECT RcMonitor;
    public RECT RcWork;
    public uint DwFlags;
}

[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
internal unsafe struct NOTIFYICONDATAW
{
    public uint CbSize;
    public nint HWnd;
    public uint UId;
    public uint UFlags;
    public uint UCallbackMessage;
    public nint HIcon;
    public fixed char SzTip[128];
    public uint DwState;
    public uint DwStateMask;
    public fixed char SzInfo[256];
    public uint UVersion;
    public fixed char SzInfoTitle[64];
    public uint DwInfoFlags;
    public Guid GuidItem;
    public nint HBalloonIcon;
}

[StructLayout(LayoutKind.Sequential)]
internal struct CREDENTIALW
{
    public uint Flags;
    public uint Type;
    public nint TargetName;
    public nint Comment;
    public uint LastWrittenLow;
    public uint LastWrittenHigh;
    public uint CredentialBlobSize;
    public nint CredentialBlob;
    public uint Persist;
    public uint AttributeCount;
    public nint Attributes;
    public nint TargetAlias;
    public nint UserName;
}

[StructLayout(LayoutKind.Sequential)]
internal struct PROCESS_POWER_THROTTLING_STATE
{
    public uint Version;
    public uint ControlMask;
    public uint StateMask;
}

[StructLayout(LayoutKind.Sequential)]
internal struct GdiplusStartupInput
{
    public uint GdiplusVersion;
    public nint DebugEventCallback;
    public int SuppressBackgroundThread;
    public int SuppressExternalCodecs;
}

[StructLayout(LayoutKind.Sequential)]
internal struct RectF
{
    public float X;
    public float Y;
    public float Width;
    public float Height;

    public readonly float Right => this.X + this.Width;

    public readonly float Bottom => this.Y + this.Height;
}

[StructLayout(LayoutKind.Sequential)]
internal struct PointF
{
    public float X;
    public float Y;

    public PointF(float x, float y)
    {
        this.X = x;
        this.Y = y;
    }
}

/// <summary>The classic open-file dialog's parameters (comdlg32).</summary>
[StructLayout(LayoutKind.Sequential)]
internal unsafe struct OPENFILENAMEW
{
    public uint LStructSize;
    public nint HwndOwner;
    public nint HInstance;
    public char* LpstrFilter;
    public char* LpstrCustomFilter;
    public uint NMaxCustFilter;
    public uint NFilterIndex;
    public char* LpstrFile;
    public uint NMaxFile;
    public char* LpstrFileTitle;
    public uint NMaxFileTitle;
    public char* LpstrInitialDir;
    public char* LpstrTitle;
    public uint Flags;
    public ushort NFileOffset;
    public ushort NFileExtension;
    public char* LpstrDefExt;
    public nint LCustData;
    public nint LpfnHook;
    public char* LpTemplateName;
    public void* PvReserved;
    public uint DwReserved;
    public uint FlagsEx;
}

[StructLayout(LayoutKind.Sequential)]
internal struct INITCOMMONCONTROLSEX
{
    public uint DwSize;
    public uint DwICC;
}

/// <summary>The header of every WM_NOTIFY message.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct NMHDR
{
    public nint HwndFrom;
    public nuint IdFrom;
    public int Code;
}

/// <summary>UDN_DELTAPOS: an up-down (spinner) arrow was pressed.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct NMUPDOWN
{
    public NMHDR Hdr;
    public int IPos;
    public int IDelta;
}

/// <summary>A tab control's tab.</summary>
[StructLayout(LayoutKind.Sequential)]
internal unsafe struct TCITEMW
{
    public uint Mask;
    public uint DwState;
    public uint DwStateMask;
    public char* PszText;
    public int CchTextMax;
    public int IImage;
    public nint LParam;
}
