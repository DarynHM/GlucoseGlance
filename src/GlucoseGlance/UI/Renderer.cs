using System.ComponentModel;
using System.Runtime.InteropServices;
using GlucoseGlance.Glucose;
using GlucoseGlance.Settings;
using GlucoseGlance.Windows;
using static GlucoseGlance.Windows.GdiPlus;

namespace GlucoseGlance.UI;

/// <summary>Colours used by the display (ARGB).</summary>
internal static class Palette
{
    public const uint Background = 0xFF121212;
    public const uint Normal = 0xFF6EDC8C;
    public const uint Warning = 0xFFFACC15;
    public const uint Urgent = 0xFFF85A5A;
    public const uint Neutral = 0xFFDCDCDC;
    public const uint IconRing = 0xFF1E1E1E;

    public static uint ForTone(DisplayTone tone) => tone switch
    {
        DisplayTone.Normal => Normal,
        DisplayTone.Warning => Warning,
        DisplayTone.Urgent => Urgent,
        _ => Neutral,
    };
}

/// <summary>The vector shapes for one display state, sized to fit the box exactly.</summary>
internal sealed class DisplayLayout : IDisposable
{
    public DisplayLayout(nint shapes, int width, int height)
    {
        this.Shapes = shapes;
        this.Width = width;
        this.Height = height;
    }

    public nint Shapes { get; private set; }

    public int Width { get; }

    public int Height { get; }

    public void Dispose()
    {
        if (this.Shapes != 0)
        {
            _ = GdipDeletePath(this.Shapes);
            this.Shapes = 0;
        }
    }
}

/// <summary>
/// Draws the value and arrow with GDI+ into a premultiplied-alpha bitmap and hands it to a
/// layered window, so the box has smooth rounded corners and true transparency. The text is
/// drawn from font outlines (the embedded Monaspace Neon unless the user picks another font),
/// so it scales to any size.
/// </summary>
internal sealed unsafe class Renderer : IDisposable
{
    private const float BaseFontSizePt = 26f;
    private const string FontResource = "GlucoseGlance.Fonts.MonaspaceNeon.ttf";

    private readonly nuint token;
    private readonly nint format;
    private readonly nint builtInFamily;
    private nint family;
    private int fontStyle;

    // What the current non-built-in font holds on to; released when the font changes
    private nint ownedFamily;
    private nint fileCollection;
    private void* fileMemory;

    public Renderer()
    {
        var input = new GdiplusStartupInput { GdiplusVersion = 1 };
        Check(GdiplusStartup(out this.token, input, 0), nameof(GdiplusStartup));
        Check(GdipStringFormatGetGenericTypographic(out this.format), nameof(GdipStringFormatGetGenericTypographic));
        this.builtInFamily = LoadBuiltInFont();
        this.UseFamily(this.builtInFamily, bold: false);
    }

    public void Dispose()
    {
        this.ReleaseChosenFont();
        _ = GdipDeleteStringFormat(this.format);
        GdiplusShutdown(this.token);
    }

    /// <summary>
    /// Switches the display font: a font file if one is given, else an installed font by name,
    /// else the built-in Monaspace Neon. If the chosen font can't be used, falls back to the
    /// built-in one and returns the reason; returns null when the chosen font is in use.
    /// </summary>
    public string? SetFont(string fontName, string fontFile, bool bold)
    {
        // Layouts already built are plain outlines, so the old font can go straight away
        this.ReleaseChosenFont();
        string? problem = null;
        try
        {
            if (fontFile.Length > 0)
            {
                problem = this.TryLoadFile(fontFile);
            }
            else if (fontName.Length > 0)
            {
                problem = this.TryLoadInstalled(fontName);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException or OutOfMemoryException)
        {
            problem = "The font couldn't be read: " + ex.Message;
        }

        var chosen = this.fileCollection != 0 || this.ownedFamily != 0;
        if (chosen && problem is null)
        {
            this.UseFamily(this.ownedFamily != 0 ? this.ownedFamily : this.family, bold);
            if (!this.HasDigits())
            {
                problem = "That font has no digits, so it can't show readings.";
            }
        }
        if (!chosen || problem is not null)
        {
            this.ReleaseChosenFont();
            this.UseFamily(this.builtInFamily, bold);
        }
        return problem;
    }

    /// <summary>The names of the font families installed on this PC, sorted.</summary>
    public static List<string> InstalledFontNames()
    {
        var names = new SortedSet<string>(StringComparer.CurrentCultureIgnoreCase);
        if (GdipNewInstalledFontCollection(out var installed) != Ok ||
            GdipGetFontCollectionFamilyCount(installed, out var count) != Ok || count <= 0)
        {
            return [];
        }
        var families = new nint[count];
        fixed (nint* list = families)
        {
            if (GdipGetFontCollectionFamilyList(installed, count, list, out var found) != Ok)
            {
                return [];
            }
            var name = stackalloc char[LF_FACESIZE];
            for (var i = 0; i < found; i++)
            {
                if (GdipGetFamilyName(list[i], name, 0) == Ok)
                {
                    var text = new string(name);
                    // "@Font" entries are vertical-text variants
                    if (text.Length > 0 && !text.StartsWith('@') && FontRules.IsValidName(text))
                    {
                        names.Add(text);
                    }
                }
            }
        }
        return [.. names];
    }

    private string? TryLoadInstalled(string name)
    {
        if (GdipCreateFontFamilyFromName(name, 0, out var found) != Ok || found == 0)
        {
            return $"The font \"{name}\" isn't installed on this PC.";
        }
        this.ownedFamily = found;
        return null;
    }

    private string? TryLoadFile(string path)
    {
        if (!FontRules.IsAllowedFile(path, out var error))
        {
            return error;
        }
        // Mapped network drives count as network shares too
        if (new DriveInfo(Path.GetPathRoot(path)!).DriveType == DriveType.Network)
        {
            return "Fonts on network drives can't be used. Copy the font file to this PC first.";
        }

        // Read the file into memory ourselves, so its size is capped and the file isn't kept locked
        using var handle = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        var length = RandomAccess.GetLength(handle);
        if (length is <= 0 or > FontRules.MaxFileBytes)
        {
            return $"That font file is empty or larger than {FontRules.MaxFileBytes / (1024 * 1024)} MB.";
        }
        var size = (int)length;
        this.fileMemory = NativeMemory.Alloc((nuint)size);
        var buffer = new Span<byte>(this.fileMemory, size);
        for (var read = 0; read < size;)
        {
            var n = RandomAccess.Read(handle, buffer[read..], read);
            if (n <= 0)
            {
                return "The font file changed while it was being read.";
            }
            read += n;
        }

        Check(GdipNewPrivateFontCollection(out this.fileCollection), nameof(GdipNewPrivateFontCollection));
        nint first;
        if (GdipPrivateAddMemoryFont(this.fileCollection, this.fileMemory, size) != Ok ||
            GdipGetFontCollectionFamilyCount(this.fileCollection, out var count) != Ok || count <= 0 ||
            GdipGetFontCollectionFamilyList(this.fileCollection, 1, &first, out var found) != Ok || found <= 0)
        {
            return "That file isn't a font Windows can use.";
        }
        this.family = first; // owned by the collection
        return null;
    }

    /// <summary>Uses a family with the closest available style to the one asked for.</summary>
    private void UseFamily(nint chosen, bool bold)
    {
        this.family = chosen;
        ReadOnlySpan<int> order = bold
            ? [FontStyleBold, FontStyleRegular, FontStyleBoldItalic, FontStyleItalic]
            : [FontStyleRegular, FontStyleBold, FontStyleItalic, FontStyleBoldItalic];
        this.fontStyle = order[0];
        foreach (var style in order)
        {
            if (GdipIsStyleAvailable(chosen, style, out var available) == Ok && available != 0)
            {
                this.fontStyle = style;
                break;
            }
        }
    }

    private bool HasDigits()
    {
        try
        {
            return this.MeasureText("0", 100).Height > 0;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    private void ReleaseChosenFont()
    {
        if (this.ownedFamily != 0)
        {
            _ = GdipDeleteFontFamily(this.ownedFamily);
            this.ownedFamily = 0;
        }
        if (this.fileCollection != 0)
        {
            _ = GdipDeletePrivateFontCollection(ref this.fileCollection);
            this.fileCollection = 0;
        }
        if (this.fileMemory is not null)
        {
            NativeMemory.Free(this.fileMemory);
            this.fileMemory = null;
        }
        this.family = this.builtInFamily;
    }

    /// <summary>Lays out the text and arrow at the given scale and DPI.</summary>
    public DisplayLayout BuildLayout(string text, Trend trend, double scale, uint dpi)
    {
        var em = BaseFontSizePt * (float)scale * dpi / 72f;

        // Size everything from the height of a digit, so the box hugs the numbers rather
        // than the font's full line height.
        var digit = this.MeasureText("0", em);
        var capHeight = Math.Max(1f, digit.Height);
        var margin = capHeight * 0.3f;
        var gap = capHeight * 0.3f;
        var x = margin;

        Check(GdipCreatePath(FillModeAlternate, out var shapes), nameof(GdipCreatePath));
        Check(GdipCreatePath(FillModeAlternate, out var textPath), nameof(GdipCreatePath));
        try
        {
            if (text.Length > 0)
            {
                var layoutRect = default(RectF);
                Check(GdipAddPathString(textPath, text, text.Length, this.family, this.fontStyle, em, layoutRect, this.format), nameof(GdipAddPathString));
                Check(GdipGetPathWorldBounds(textPath, out var bounds, 0, 0), nameof(GdipGetPathWorldBounds));
                if (bounds.Width > 0)
                {
                    Translate(textPath, x - bounds.X, margin - digit.Y);
                    Check(GdipAddPathPath(shapes, textPath, 0), nameof(GdipAddPathPath));
                    x += bounds.Width;
                }
            }

            if (TrendInfo.TryGetArrow(trend, out var angle, out var count))
            {
                x += gap;
                var size = capHeight;
                var step = size * 0.6f;
                for (var i = 0; i < count; i++)
                {
                    AddArrow(shapes, x + (size / 2) + (i * step), margin + (capHeight / 2), size, angle);
                }
                x += size + ((count - 1) * step);
            }
        }
        catch
        {
            _ = GdipDeletePath(shapes);
            throw;
        }
        finally
        {
            _ = GdipDeletePath(textPath);
        }

        return new DisplayLayout(shapes, (int)Math.Ceiling(x + margin), (int)Math.Ceiling(capHeight + (margin * 2)));
    }

    /// <summary>Draws the layout into the layered window, optionally moving it.</summary>
    public void Present(nint hwnd, DisplayLayout layout, uint textColor, byte opacity, POINT? moveTo)
    {
        var width = layout.Width;
        var height = layout.Height;
        var screenDc = User32.GetDC(0);
        var memoryDc = Gdi32.CreateCompatibleDC(screenDc);
        var dib = CreateDib(memoryDc, width, height, out var bits);
        var previous = Gdi32.SelectObject(memoryDc, dib);
        try
        {
            using (var canvas = new Canvas(bits, width, height))
            {
                var radius = height * 0.22f;
                Check(GdipCreatePath(FillModeAlternate, out var box), nameof(GdipCreatePath));
                try
                {
                    AddRoundedRect(box, 0, 0, width, height, radius);
                    canvas.Fill(box, Palette.Background);
                }
                finally
                {
                    _ = GdipDeletePath(box);
                }
                canvas.Fill(layout.Shapes, textColor);
            }

            var size = new SIZE { Cx = width, Cy = height };
            var source = new POINT(0, 0);
            var blend = new BLENDFUNCTION { SourceConstantAlpha = opacity, AlphaFormat = User32.AC_SRC_ALPHA };
            var target = moveTo.GetValueOrDefault();
            User32.UpdateLayeredWindow(
                hwnd, screenDc, moveTo.HasValue ? &target : null, &size, memoryDc, &source, 0, &blend, User32.ULW_ALPHA);
        }
        finally
        {
            Gdi32.SelectObject(memoryDc, previous);
            Gdi32.DeleteObject(dib);
            Gdi32.DeleteDC(memoryDc);
            _ = User32.ReleaseDC(0, screenDc);
        }
    }

    /// <summary>A round tray icon in the given colour, with a dark ring so it shows on light and dark taskbars.</summary>
    public static nint CreateDotIcon(uint color, int size)
    {
        var dib = CreateDib(0, size, size, out var bits);
        var mask = Gdi32.CreateBitmap(size, size, 1, 1, 0);
        try
        {
            using (var canvas = new Canvas(bits, size, size))
            {
                var inset = size * 0.06f;
                var ring = size * 0.1f;
                canvas.FillEllipse(inset, inset, size - (2 * inset), size - (2 * inset), Palette.IconRing);
                canvas.FillEllipse(inset + ring, inset + ring, size - (2 * (inset + ring)), size - (2 * (inset + ring)), color);
            }
            var info = new ICONINFO { FIcon = 1, HbmMask = mask, HbmColor = dib };
            var icon = User32.CreateIconIndirect(info);
            if (icon == 0)
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError());
            }
            return icon;
        }
        finally
        {
            Gdi32.DeleteObject(mask);
            Gdi32.DeleteObject(dib);
        }
    }

    /// <summary>
    /// Loads the embedded Monaspace Neon (already the SemiBold weight). It stays loaded for the
    /// life of the process, as the fallback for any other font.
    /// </summary>
    private static nint LoadBuiltInFont()
    {
        using (var stream = typeof(Renderer).Assembly.GetManifestResourceStream(FontResource))
        {
            if (stream is not null && stream.Length is > 0 and < 8 * 1024 * 1024)
            {
                // GDI+ reads the font from this memory for as long as it's in use: never freed
                var length = (int)stream.Length;
                var memory = NativeMemory.Alloc((nuint)length);
                stream.ReadExactly(new Span<byte>(memory, length));
                nint first;
                if (GdipNewPrivateFontCollection(out var collection) == Ok &&
                    GdipPrivateAddMemoryFont(collection, memory, length) == Ok &&
                    GdipGetFontCollectionFamilyCount(collection, out var count) == Ok && count > 0 &&
                    GdipGetFontCollectionFamilyList(collection, 1, &first, out var found) == Ok && found > 0)
                {
                    return first;
                }
            }
        }
        Check(GdipCreateFontFamilyFromName("Segoe UI", 0, out var fallback), nameof(GdipCreateFontFamilyFromName));
        return fallback;
    }

    private RectF MeasureText(string text, float em)
    {
        Check(GdipCreatePath(FillModeAlternate, out var path), nameof(GdipCreatePath));
        try
        {
            var layoutRect = default(RectF);
            Check(GdipAddPathString(path, text, text.Length, this.family, this.fontStyle, em, layoutRect, this.format), nameof(GdipAddPathString));
            Check(GdipGetPathWorldBounds(path, out var bounds, 0, 0), nameof(GdipGetPathWorldBounds));
            return bounds;
        }
        finally
        {
            _ = GdipDeletePath(path);
        }
    }

    private static void Translate(nint path, float dx, float dy)
    {
        Check(GdipCreateMatrix(out var matrix), nameof(GdipCreateMatrix));
        try
        {
            Check(GdipTranslateMatrix(matrix, dx, dy, MatrixOrderPrepend), nameof(GdipTranslateMatrix));
            Check(GdipTransformPath(path, matrix), nameof(GdipTransformPath));
        }
        finally
        {
            _ = GdipDeleteMatrix(matrix);
        }
    }

    /// <summary>A solid arrow of the given size, centred on a point and rotated counter-clockwise by angle.</summary>
    private static void AddArrow(nint path, float centerX, float centerY, float size, float angle)
    {
        var half = size / 2;
        var shaft = size * 0.17f;
        var headLength = size * 0.5f;
        var headWidth = size * 0.42f;
        var points = stackalloc PointF[]
        {
            new(-half, -shaft / 2),
            new(half - headLength, -shaft / 2),
            new(half - headLength, -headWidth),
            new(half, 0),
            new(half - headLength, headWidth),
            new(half - headLength, shaft / 2),
            new(-half, shaft / 2),
        };

        Check(GdipCreateMatrix(out var matrix), nameof(GdipCreateMatrix));
        try
        {
            Check(GdipTranslateMatrix(matrix, centerX, centerY, MatrixOrderPrepend), nameof(GdipTranslateMatrix));
            // screen y points down, so a counter-clockwise angle is a negative rotation
            Check(GdipRotateMatrix(matrix, -angle, MatrixOrderPrepend), nameof(GdipRotateMatrix));
            Check(GdipTransformMatrixPoints(matrix, points, 7), nameof(GdipTransformMatrixPoints));
        }
        finally
        {
            _ = GdipDeleteMatrix(matrix);
        }
        Check(GdipAddPathPolygon(path, points, 7), nameof(GdipAddPathPolygon));
    }

    private static void AddRoundedRect(nint path, float x, float y, float width, float height, float radius)
    {
        var d = Math.Min(radius * 2, Math.Min(width, height));
        Check(GdipAddPathArc(path, x, y, d, d, 180, 90), nameof(GdipAddPathArc));
        Check(GdipAddPathArc(path, x + width - d, y, d, d, 270, 90), nameof(GdipAddPathArc));
        Check(GdipAddPathArc(path, x + width - d, y + height - d, d, d, 0, 90), nameof(GdipAddPathArc));
        Check(GdipAddPathArc(path, x, y + height - d, d, d, 90, 90), nameof(GdipAddPathArc));
        Check(GdipClosePathFigure(path), nameof(GdipClosePathFigure));
    }

    private static nint CreateDib(nint hdc, int width, int height, out nint bits)
    {
        var header = new BITMAPINFOHEADER
        {
            BiSize = (uint)sizeof(BITMAPINFOHEADER),
            BiWidth = width,
            BiHeight = -height, // top-down
            BiPlanes = 1,
            BiBitCount = 32,
            BiCompression = Gdi32.BI_RGB,
        };
        var dib = Gdi32.CreateDIBSection(hdc, header, Gdi32.DIB_RGB_COLORS, out bits, 0, 0);
        if (dib == 0 || bits == 0)
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError());
        }
        return dib;
    }

    /// <summary>A GDI+ drawing surface over a 32-bit premultiplied-alpha pixel buffer.</summary>
    private readonly struct Canvas : IDisposable
    {
        private readonly nint bitmap;
        private readonly nint graphics;

        public Canvas(nint bits, int width, int height)
        {
            Check(GdipCreateBitmapFromScan0(width, height, width * 4, PixelFormat32bppPARGB, bits, out this.bitmap), nameof(GdipCreateBitmapFromScan0));
            Check(GdipGetImageGraphicsContext(this.bitmap, out this.graphics), nameof(GdipGetImageGraphicsContext));
            Check(GdipSetSmoothingMode(this.graphics, SmoothingModeAntiAlias), nameof(GdipSetSmoothingMode));
            Check(GdipSetPixelOffsetMode(this.graphics, PixelOffsetModeHighQuality), nameof(GdipSetPixelOffsetMode));
            Check(GdipGraphicsClear(this.graphics, 0), nameof(GdipGraphicsClear));
        }

        public void Fill(nint path, uint color)
        {
            Check(GdipCreateSolidFill(color, out var brush), nameof(GdipCreateSolidFill));
            try
            {
                Check(GdipFillPath(this.graphics, brush, path), nameof(GdipFillPath));
            }
            finally
            {
                _ = GdipDeleteBrush(brush);
            }
        }

        public void FillEllipse(float x, float y, float width, float height, uint color)
        {
            Check(GdipCreateSolidFill(color, out var brush), nameof(GdipCreateSolidFill));
            try
            {
                Check(GdipFillEllipse(this.graphics, brush, x, y, width, height), nameof(GdipFillEllipse));
            }
            finally
            {
                _ = GdipDeleteBrush(brush);
            }
        }

        public void Dispose()
        {
            _ = GdipDeleteGraphics(this.graphics);
            _ = GdipDisposeImage(this.bitmap);
        }
    }
}
