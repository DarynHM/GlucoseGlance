using System.Reflection;

namespace GlucoseGlance;

internal static class AppInfo
{
    public const string Name = "GlucoseGlance";

    public static string Version { get; } =
        typeof(AppInfo).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0]
        ?? "0.0.0";

    /// <summary>How numbers are shown and read: always with "." for decimals (6.5), whatever the Windows region uses.</summary>
    public static System.Globalization.CultureInfo Numbers => System.Globalization.CultureInfo.InvariantCulture;

    /// <summary>%LOCALAPPDATA%\GlucoseGlance, for the error log.</summary>
    public static string LocalDataDirectory { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Name);
}

/// <summary>
/// A small, size-capped error log. Messages come from exceptions raised by this app, which
/// never include the access token.
/// </summary>
internal static class Log
{
    private const long MaxBytes = 64 * 1024;
    private static readonly Lock Gate = new();

    public static void Error(string context, Exception ex)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(AppInfo.LocalDataDirectory);
                var path = Path.Combine(AppInfo.LocalDataDirectory, "error.log");
                var info = new FileInfo(path);
                if (info.Exists && info.Length > MaxBytes)
                {
                    File.Delete(path);
                }
                File.AppendAllText(path, $"{DateTimeOffset.Now:u} {context}: {ex.GetType().Name}: {ex.Message}{Environment.NewLine}");
            }
        }
        catch (IOException)
        {
            // logging must never take the app down
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
