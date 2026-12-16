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
    public const uint IconOutline = 0xE0101010;
    public const uint Details = 0xFFA8A8A8;
    public const uint GraphBand = 0x1FFFFFFF; // the target range behind the graph

    public static uint ForTone(DisplayTone tone) => tone switch
    {
        DisplayTone.Normal => Normal,
        DisplayTone.Warning => Warning,
        DisplayTone.Urgent => Urgent,
        _ => Neutral,
    };

    public static uint ForLevel(GlucoseLevel level) => level switch
    {
        GlucoseLevel.UrgentLow or GlucoseLevel.UrgentHigh => Urgent,
        GlucoseLevel.Low or GlucoseLevel.High => Warning,
        _ => Normal,
    };
}

/// <summary>One graph point in box pixels, with its colour.</summary>
internal readonly record struct GraphDot(float X, float Y, uint Color);

/// <summary>The vector shapes for one display state, sized to fit the box exactly.</summary>
internal sealed class DisplayLayout : IDisposable
{
    public DisplayLayout(nint shapes, nint details, int width, int height)
    {
        this.Shapes = shapes;
        this.Details = details;
        this.Width = width;
        this.Height = height;
    }

    /// <summary>The value and arrow, drawn in the reading's colour.</summary>
    public nint Shapes { get; private set; }

    /// <summary>The small details line, or 0.</summary>
    public nint Details { get; private set; }

    /// <summary>The graph's target-range band (empty when there's no graph).</summary>
    public RectF Band { get; init; }

    public IReadOnlyList<GraphDot> Dots { get; init; } = [];

    public float DotRadius { get; init; }

    public int Width { get; }

    public int Height { get; }

    public void Dispose()
    {
        if (this.Shapes != 0)
        {
            _ = GdipDeletePath(this.Shapes);
            this.Shapes = 0;
        }
        if (this.Details != 0)
        {
            _ = GdipDeletePath(this.Details);
            this.Details = 0;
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

    /// <summary>Goes up each time the font changes, so cached drawings (the tray icon) know to redraw.</summary>
    public int FontVersion { get; private set; }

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
        this.FontVersion++;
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

    /// <summary>Lays out the value, arrow, optional details line and optional graph at the given scale and DPI.</summary>
    public DisplayLayout BuildLayout(DisplayState state, double scale, uint dpi)
    {
        var em = BaseFontSizePt * (float)scale * dpi / 72f;

        // Size everything from the height of a digit, so the box hugs the numbers rather
        // than the font's full line height.
        var digit = this.MeasureText("0", em);
        var capHeight = Math.Max(1f, digit.Height);
        var margin = capHeight * 0.3f;
        var gap = capHeight * 0.3f;
        var x = margin;
        var bottom = margin + capHeight;
        nint details = 0;

        Check(GdipCreatePath(FillModeAlternate, out var shapes), nameof(GdipCreatePath));
        try
        {
            x += this.AddText(shapes, state.Text, em, x, margin, digit);
            if (TrendInfo.TryGetArrow(state.Trend, out var angle, out var count))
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
            var right = x;

            // Details: a small grey line such as "+0.3 Â· 4 min"
            if (state.Details.Length > 0)
            {
                var smallEm = em * 0.42f;
                var smallDigit = this.MeasureText("0", smallEm);
                var top = bottom + (capHeight * 0.28f);
                Check(GdipCreatePath(FillModeAlternate, out details), nameof(GdipCreatePath));
                var width = this.AddText(details, state.Details, smallEm, margin, top, smallDigit);
                right = Math.Max(right, margin + width);
                bottom = top + smallDigit.Height;
            }

            // Graph: dots coloured by range over a faint band showing the target range
            var band = default(RectF);
            var dots = new List<GraphDot>();
            var dotRadius = Math.Max(1f, capHeight * 0.055f);
            if (state.Graph is { Points.Count: > 0 } graph)
            {
                var top = bottom + (capHeight * 0.35f);
                var height = capHeight * 1.15f;
                var width = Math.Max(right - margin, capHeight * 4.5f);
                right = Math.Max(right, margin + width);

                var t = graph.Thresholds;
                var low = Math.Max(39, Math.Min(graph.Points.Min(p => p.MgDl), t.LowMgDl) - 10);
                var high = Math.Min(401, Math.Max(graph.Points.Max(p => p.MgDl), t.HighMgDl) + 10);
                float Y(double mgDl) => top + dotRadius + (float)((high - Math.Clamp(mgDl, low, high)) / (high - low)) * (height - (2 * dotRadius));
                var span = Math.Max(1, (graph.To - graph.From).TotalSeconds);
                foreach (var point in graph.Points)
                {
                    var fraction = Math.Clamp((point.Time - graph.From).TotalSeconds / span, 0, 1);
                    var px = margin + dotRadius + ((float)fraction * (width - (2 * dotRadius)));
                    dots.Add(new GraphDot(px, Y(point.MgDl), Palette.ForLevel(t.Classify(point.MgDl))));
                }
                var bandTop = Y(t.HighMgDl);
                band = new RectF { X = margin, Y = bandTop, Width = width, Height = Y(t.LowMgDl) - bandTop };
                bottom = top + height;
            }

            return new DisplayLayout(shapes, details, (int)Math.Ceiling(right + margin), (int)Math.Ceiling(bottom + margin))
            {
                Band = band,
                Dots = dots,
                DotRadius = dotRadius,
            };
        }
        catch
        {
            _ = GdipDeletePath(shapes);
            if (details != 0)
            {
                _ = GdipDeletePath(details);
            }
            throw;
        }
    }

    /// <summary>Adds text with its top-left at (left, top), aligned on digit height; returns its width.</summary>
    private float AddText(nint target, string text, float em, float left, float top, RectF digit)
    {
        if (text.Length == 0)
        {
            return 0;
        }
        Check(GdipCreatePath(FillModeAlternate, out var path), nameof(GdipCreatePath));
        try
        {
            var layoutRect = default(RectF);
            Check(GdipAddPathString(path, text, text.Length, this.family, this.fontStyle, em, layoutRect, this.format), nameof(GdipAddPathString));
            Check(GdipGetPathWorldBounds(path, out var bounds, 0, 0), nameof(GdipGetPathWorldBounds));
            if (bounds.Width <= 0)
            {
                return 0;
            }
            Translate(path, left - bounds.X, top - digit.Y);
            Check(GdipAddPathPath(target, path, 0), nameof(GdipAddPathPath));
            return bounds.Width;
        }
        finally
        {
            _ = GdipDeletePath(path);
        }
    }

    /// <summary>Draws the layout into the layered window, optionally moving it.</summary>
    /// <param name="cornerPercent">Corner radius as a percentage of the box's shorter side: 0 square, 50 round.</param>
    public static void Present(nint hwnd, DisplayLayout layout, uint textColor, byte opacity, int cornerPercent, POINT? moveTo)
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
                var radius = Math.Min(width, height) * Math.Clamp(cornerPercent, 0, 50) / 100f;
                canvas.FillShape(path => AddRoundedRect(path, 0, 0, width, height, radius), Palette.Background);
                if (layout.Band.Width > 0 && layout.Band.Height > 0)
                {
                    var band = layout.Band;
                    canvas.FillShape(path => AddRoundedRect(path, band.X, band.Y, band.Width, band.Height, 0), Palette.GraphBand);
                }
                canvas.Fill(layout.Shapes, textColor);
                if (layout.Details != 0)
                {
                    canvas.Fill(layout.Details, Palette.Details);
                }
                canvas.FillDots(layout.Dots, layout.DotRadius);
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

    /// <summary>
    /// The notification area icon for a reading, in its colour: the trend arrow (a dash when
    /// there's no trend), the value, or a plain dot. Arrow and value get a thin dark outline so
    /// they stand out on both light and dark taskbars.
    /// </summary>
    public nint CreateTrayIcon(TrayIconStyle style, DisplayState state, int size)
    {
        var color = Palette.ForTone(state.Tone);
        if (style == TrayIconStyle.Dot)
        {
            return CreateIcon(size, canvas =>
            {
                var inset = size * 0.06f;
                var ring = size * 0.1f;
                canvas.FillEllipse(inset, inset, size - (2 * inset), size - (2 * inset), Palette.IconRing);
                canvas.FillEllipse(inset + ring, inset + ring, size - (2 * (inset + ring)), size - (2 * (inset + ring)), color);
            });
        }

        Check(GdipCreatePath(FillModeAlternate, out var path), nameof(GdipCreatePath));
        try
        {
            var centre = size / 2f;
            if (style == TrayIconStyle.Value)
            {
                // Just the number; "--" when there's no current value (N/A, Stale)
                var text = state.Text.Length > 0 && char.IsAsciiDigit(state.Text[0]) ? state.Text : "--";
                var layoutRect = default(RectF);
                Check(GdipAddPathString(path, text, text.Length, this.family, this.fontStyle, size, layoutRect, this.format), nameof(GdipAddPathString));
                Check(GdipGetPathWorldBounds(path, out var bounds, 0, 0), nameof(GdipGetPathWorldBounds));
                if (bounds.Width > 0 && bounds.Height > 0)
                {
                    var fit = Math.Min(size * 1.0f / bounds.Width, size * 0.9f / bounds.Height);
                    Check(GdipCreateMatrix(out var matrix), nameof(GdipCreateMatrix));
                    try
                    {
                        // Applied bottom-up: centre the text on the origin, scale it, move it to the icon's centre
                        Check(GdipTranslateMatrix(matrix, centre, centre, MatrixOrderPrepend), nameof(GdipTranslateMatrix));
                        Check(GdipScaleMatrix(matrix, fit, fit, MatrixOrderPrepend), nameof(GdipScaleMatrix));
                        Check(GdipTranslateMatrix(matrix, -(bounds.X + (bounds.Width / 2)), -(bounds.Y + (bounds.Height / 2)), MatrixOrderPrepend), nameof(GdipTranslateMatrix));
                        Check(GdipTransformPath(path, matrix), nameof(GdipTransformPath));
                    }
                    finally
                    {
                        _ = GdipDeleteMatrix(matrix);
                    }
                }
            }
            else if (TrendInfo.TryGetArrow(state.Trend, out var angle, out var count))
            {
                if (count == 1)
                {
                    AddArrow(path, centre, centre, size * 0.86f, angle);
                }
                else
                {
                    // Double arrows are vertical: put them side by side
                    var arrow = size * 0.62f;
                    AddArrow(path, centre - (size * 0.21f), centre, arrow, angle);
                    AddArrow(path, centre + (size * 0.21f), centre, arrow, angle);
                }
            }
            else
            {
                AddRoundedRect(path, size * 0.16f, size * 0.42f, size * 0.68f, size * 0.16f, size * 0.08f);
            }

            return CreateIcon(size, canvas =>
            {
                // A thinner outline for text, which has finer strokes than the arrow
                canvas.Outline(path, Palette.IconOutline, style == TrayIconStyle.Value ? Math.Max(1f, size / 22f) : Math.Max(1.5f, size / 12f));
                canvas.Fill(path, color);
            });
        }
        finally
        {
            _ = GdipDeletePath(path);
        }
    }

    private static nint CreateIcon(int size, Action<Canvas> draw)
    {
        var dib = CreateDib(0, size, size, out var bits);
        var mask = Gdi32.CreateBitmap(size, size, 1, 1, 0);
        try
        {
            using (var canvas = new Canvas(bits, size, size))
            {
                draw(canvas);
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
        if (d < 1)
        {
            // Square corners (GDI+ rejects zero-size arcs)
            var corners = stackalloc PointF[] { new(x, y), new(x + width, y), new(x + width, y + height), new(x, y + height) };
            Check(GdipAddPathPolygon(path, corners, 4), nameof(GdipAddPathPolygon));
            return;
        }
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

        /// <summary>Fills a shape built by <paramref name="build"/> into a temporary path.</summary>
        public void FillShape(Action<nint> build, uint color)
        {
            Check(GdipCreatePath(FillModeAlternate, out var path), nameof(GdipCreatePath));
            try
            {
                build(path);
                this.Fill(path, color);
            }
            finally
            {
                _ = GdipDeletePath(path);
            }
        }

        /// <summary>Draws a path's outline with round joins.</summary>
        public void Outline(nint path, uint color, float width)
        {
            Check(GdipCreatePen1(color, width, UnitPixel, out var pen), nameof(GdipCreatePen1));
            try
            {
                Check(GdipSetPenLineJoin(pen, LineJoinRound), nameof(GdipSetPenLineJoin));
                Check(GdipDrawPath(this.graphics, pen, path), nameof(GdipDrawPath));
            }
            finally
            {
                _ = GdipDeletePen(pen);
            }
        }

        /// <summary>Graph dots, with one brush per colour rather than one per dot.</summary>
        public void FillDots(IReadOnlyList<GraphDot> dots, float radius)
        {
            foreach (var group in dots.GroupBy(d => d.Color))
            {
                Check(GdipCreateSolidFill(group.Key, out var brush), nameof(GdipCreateSolidFill));
                try
                {
                    foreach (var dot in group)
                    {
                        Check(GdipFillEllipse(this.graphics, brush, dot.X - radius, dot.Y - radius, radius * 2, radius * 2), nameof(GdipFillEllipse));
                    }
                }
                finally
                {
                    _ = GdipDeleteBrush(brush);
                }
            }
        }

        public void Dispose()
        {
            _ = GdipDeleteGraphics(this.graphics);
            _ = GdipDisposeImage(this.bitmap);
        }
    }
}
