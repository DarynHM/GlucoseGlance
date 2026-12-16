using System.Diagnostics.CodeAnalysis;

namespace GlucoseGlance.Settings;

/// <summary>Which fonts and font files the display may use.</summary>
public static class FontRules
{
    /// <summary>Largest font file that will be loaded (big CJK fonts are 20-30 MB).</summary>
    public const long MaxFileBytes = 48L * 1024 * 1024;

    /// <summary>Windows font family names are at most 31 characters.</summary>
    public const int MaxNameLength = 31;

    private const int MaxPathLength = 1024;

    private static readonly string[] Extensions = [".ttf", ".otf", ".ttc"];

    /// <summary>True for a usable installed-font family name (empty means the built-in font).</summary>
    public static bool IsValidName(string? name) =>
        name is not null && name.Length <= MaxNameLength && !name.Any(char.IsControl) && name.Trim() == name;

    /// <summary>
    /// Checks a font file path before anything opens it: a full local path to a .ttf, .otf or
    /// .ttc file. Network and device paths are refused, because opening a file on a network share
    /// makes Windows sign in to that server with your Windows credentials.
    /// </summary>
    public static bool IsAllowedFile(string? path, [NotNullWhen(false)] out string? error)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            error = "Choose a font file.";
            return false;
        }
        if (path.Length > MaxPathLength || path.Any(char.IsControl))
        {
            error = "That isn't a valid file path.";
            return false;
        }
        if (path.StartsWith(@"\\", StringComparison.Ordinal) || path.StartsWith("//", StringComparison.Ordinal) ||
            path.StartsWith(@"\/", StringComparison.Ordinal) || path.StartsWith(@"/\", StringComparison.Ordinal))
        {
            error = "Fonts on network shares can't be used. Copy the font file to this PC first.";
            return false;
        }
        if (!Path.IsPathFullyQualified(path))
        {
            error = @"Use the font file's full path, for example C:\Fonts\MyFont.ttf.";
            return false;
        }
        var extension = Path.GetExtension(path);
        if (!Extensions.Any(e => e.Equals(extension, StringComparison.OrdinalIgnoreCase)))
        {
            error = "Choose a .ttf, .otf or .ttc font file.";
            return false;
        }
        error = null;
        return true;
    }
}
