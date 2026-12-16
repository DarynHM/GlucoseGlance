using System.Text.Json;
using System.Text.Json.Serialization;

namespace GlucoseGlance.Settings;

/// <summary>Loads and saves <see cref="AppSettings"/> as JSON in the user's AppData folder.</summary>
public sealed class SettingsStore
{
    public SettingsStore(string? directory = null)
    {
        this.Directory = directory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "GlucoseGlance");
    }

    public string Directory { get; }

    public string FilePath => Path.Combine(this.Directory, "settings.json");

    /// <summary>Returns the saved settings, or defaults if there are none or the file can't be read.</summary>
    public AppSettings Load()
    {
        try
        {
            if (!File.Exists(this.FilePath))
            {
                return new AppSettings();
            }
            using var stream = File.OpenRead(this.FilePath);
            var settings = JsonSerializer.Deserialize(stream, SettingsJsonContext.Default.AppSettings);
            return (settings ?? new AppSettings()).Normalize();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return new AppSettings();
        }
    }

    /// <summary>Saves the settings, replacing the old file only once the new one is fully written.</summary>
    public void Save(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        System.IO.Directory.CreateDirectory(this.Directory);
        var temp = this.FilePath + ".tmp";
        File.WriteAllBytes(temp, JsonSerializer.SerializeToUtf8Bytes(settings, SettingsJsonContext.Default.AppSettings));
        File.Move(temp, this.FilePath, overwrite: true);
    }
}

[JsonSourceGenerationOptions(
    WriteIndented = true,
    MaxDepth = 8,
    UseStringEnumConverter = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(AppSettings))]
internal sealed partial class SettingsJsonContext : JsonSerializerContext
{
}
