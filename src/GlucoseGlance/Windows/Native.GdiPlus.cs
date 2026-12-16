using System.Runtime.InteropServices;

namespace GlucoseGlance.Windows;

/// <summary>The GDI+ flat API, used for anti-aliased text outlines and shapes.</summary>
internal static unsafe partial class GdiPlus
{
    private const string Dll = "gdiplus.dll";

    public const int Ok = 0;
    public const int PixelFormat32bppPARGB = 0x000E200B;
    public const int SmoothingModeAntiAlias = 4;
    public const int PixelOffsetModeHighQuality = 2;
    public const int FillModeAlternate = 0;
    public const int FillModeWinding = 1;
    public const int MatrixOrderPrepend = 0;
    public const int FontStyleRegular = 0;
    public const int FontStyleBold = 1;
    public const int FontStyleItalic = 2;
    public const int FontStyleBoldItalic = 3;
    public const int LF_FACESIZE = 32;

    public static void Check(int status, string function)
    {
        if (status != Ok)
        {
            throw new InvalidOperationException($"GDI+ {function} failed with status {status}.");
        }
    }

    [LibraryImport(Dll)]
    public static partial int GdiplusStartup(out nuint token, in GdiplusStartupInput input, nint output);

    [LibraryImport(Dll)]
    public static partial void GdiplusShutdown(nuint token);

    [LibraryImport(Dll)]
    public static partial int GdipNewPrivateFontCollection(out nint collection);

    [LibraryImport(Dll)]
    public static partial int GdipPrivateAddMemoryFont(nint collection, void* memory, int length);

    [LibraryImport(Dll)]
    public static partial int GdipGetFontCollectionFamilyCount(nint collection, out int count);

    [LibraryImport(Dll)]
    public static partial int GdipGetFontCollectionFamilyList(nint collection, int numSought, nint* families, out int numFound);

    [LibraryImport(Dll)]
    public static partial int GdipDeletePrivateFontCollection(ref nint collection);

    /// <summary>The fonts installed on this PC. Owned by GDI+: never delete it.</summary>
    [LibraryImport(Dll)]
    public static partial int GdipNewInstalledFontCollection(out nint collection);

    [LibraryImport(Dll, StringMarshalling = StringMarshalling.Utf16)]
    public static partial int GdipCreateFontFamilyFromName(string name, nint collection, out nint family);

    [LibraryImport(Dll)]
    public static partial int GdipDeleteFontFamily(nint family);

    /// <summary>Writes the family name (at most LF_FACESIZE chars, including the terminator) into name.</summary>
    [LibraryImport(Dll)]
    public static partial int GdipGetFamilyName(nint family, char* name, ushort language);

    [LibraryImport(Dll)]
    public static partial int GdipIsStyleAvailable(nint family, int style, out int available);

    [LibraryImport(Dll)]
    public static partial int GdipStringFormatGetGenericTypographic(out nint format);

    [LibraryImport(Dll)]
    public static partial int GdipDeleteStringFormat(nint format);

    [LibraryImport(Dll)]
    public static partial int GdipCreatePath(int fillMode, out nint path);

    [LibraryImport(Dll)]
    public static partial int GdipDeletePath(nint path);

    [LibraryImport(Dll, StringMarshalling = StringMarshalling.Utf16)]
    public static partial int GdipAddPathString(
        nint path, string text, int length, nint family, int style, float emSize, in RectF layoutRect, nint format);

    [LibraryImport(Dll)]
    public static partial int GdipGetPathWorldBounds(nint path, out RectF bounds, nint matrix, nint pen);

    [LibraryImport(Dll)]
    public static partial int GdipAddPathPolygon(nint path, PointF* points, int count);

    [LibraryImport(Dll)]
    public static partial int GdipAddPathPath(nint path, nint addingPath, int connect);

    [LibraryImport(Dll)]
    public static partial int GdipAddPathArc(nint path, float x, float y, float width, float height, float startAngle, float sweepAngle);

    [LibraryImport(Dll)]
    public static partial int GdipClosePathFigure(nint path);

    [LibraryImport(Dll)]
    public static partial int GdipTransformPath(nint path, nint matrix);

    [LibraryImport(Dll)]
    public static partial int GdipCreateMatrix(out nint matrix);

    [LibraryImport(Dll)]
    public static partial int GdipDeleteMatrix(nint matrix);

    [LibraryImport(Dll)]
    public static partial int GdipTranslateMatrix(nint matrix, float offsetX, float offsetY, int order);

    [LibraryImport(Dll)]
    public static partial int GdipRotateMatrix(nint matrix, float angle, int order);

    [LibraryImport(Dll)]
    public static partial int GdipTransformMatrixPoints(nint matrix, PointF* points, int count);

    [LibraryImport(Dll)]
    public static partial int GdipCreateBitmapFromScan0(int width, int height, int stride, int format, nint scan0, out nint bitmap);

    [LibraryImport(Dll)]
    public static partial int GdipGetImageGraphicsContext(nint image, out nint graphics);

    [LibraryImport(Dll)]
    public static partial int GdipDisposeImage(nint image);

    [LibraryImport(Dll)]
    public static partial int GdipDeleteGraphics(nint graphics);

    [LibraryImport(Dll)]
    public static partial int GdipSetSmoothingMode(nint graphics, int mode);

    [LibraryImport(Dll)]
    public static partial int GdipSetPixelOffsetMode(nint graphics, int mode);

    [LibraryImport(Dll)]
    public static partial int GdipGraphicsClear(nint graphics, uint argb);

    [LibraryImport(Dll)]
    public static partial int GdipCreateSolidFill(uint argb, out nint brush);

    [LibraryImport(Dll)]
    public static partial int GdipDeleteBrush(nint brush);

    [LibraryImport(Dll)]
    public static partial int GdipFillPath(nint graphics, nint brush, nint path);

    [LibraryImport(Dll)]
    public static partial int GdipFillEllipse(nint graphics, nint brush, float x, float y, float width, float height);

    public const int UnitPixel = 2;
    public const int LineJoinRound = 2;

    [LibraryImport(Dll)]
    public static partial int GdipCreatePen1(uint argb, float width, int unit, out nint pen);

    [LibraryImport(Dll)]
    public static partial int GdipSetPenLineJoin(nint pen, int lineJoin);

    [LibraryImport(Dll)]
    public static partial int GdipDeletePen(nint pen);

    [LibraryImport(Dll)]
    public static partial int GdipDrawPath(nint graphics, nint pen, nint path);

    [LibraryImport(Dll)]
    public static partial int GdipScaleMatrix(nint matrix, float scaleX, float scaleY, int order);
}
