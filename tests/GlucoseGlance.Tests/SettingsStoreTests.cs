using GlucoseGlance.Glucose;
using GlucoseGlance.Settings;

namespace GlucoseGlance.Tests;

public sealed class SettingsStoreTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "GlucoseGlance.Tests." + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(this.directory))
        {
            Directory.Delete(this.directory, recursive: true);
        }
    }

    [Fact]
    public void Returns_defaults_when_nothing_is_saved()
    {
        var settings = new SettingsStore(this.directory).Load();
        Assert.Equal("", settings.NightscoutUrl);
        Assert.Equal(GlucoseUnit.MmolL, settings.Units);
        Assert.True(settings.AlwaysOnTop);
    }

    [Fact]
    public void Saves_and_loads_settings()
    {
        var store = new SettingsStore(this.directory);
        var original = new AppSettings
        {
            NightscoutUrl = "https://ns.example/",
            Units = GlucoseUnit.MgDl,
            Scale = 1.75,
            ClickThrough = true,
            WindowX = -1200,
            WindowY = 40,
        };
        store.Save(original);

        var loaded = store.Load();
        Assert.Equal("https://ns.example/", loaded.NightscoutUrl);
        Assert.Equal(GlucoseUnit.MgDl, loaded.Units);
        Assert.Equal(1.75, loaded.Scale);
        Assert.True(loaded.ClickThrough);
        Assert.Equal(-1200, loaded.WindowX);
        Assert.Equal(40, loaded.WindowY);
    }

    [Fact]
    public void Writes_readable_json_without_secrets_or_computed_values()
    {
        var store = new SettingsStore(this.directory);
        store.Save(new AppSettings { NightscoutUrl = "https://ns.example/" });

        var json = File.ReadAllText(store.FilePath);
        Assert.Contains("\"Units\": \"MmolL\"", json, StringComparison.Ordinal);
        Assert.DoesNotContain("Thresholds", json, StringComparison.Ordinal);
        Assert.DoesNotContain("DisplayOptions", json, StringComparison.Ordinal);
        Assert.DoesNotContain("token", json, StringComparison.OrdinalIgnoreCase);
        Assert.False(File.Exists(store.FilePath + ".tmp"));
    }

    [Theory]
    [InlineData("not json at all")]
    [InlineData("{\"Units\": \"Kilograms\"}")]
    [InlineData("{\"RefreshSeconds\": \"soon\"}")]
    public void Falls_back_to_defaults_for_a_damaged_file(string content)
    {
        var store = new SettingsStore(this.directory);
        Directory.CreateDirectory(this.directory);
        File.WriteAllText(store.FilePath, content);

        var settings = store.Load();
        Assert.Equal(GlucoseUnit.MmolL, settings.Units);
        Assert.Equal(60, settings.RefreshSeconds);
    }

    [Fact]
    public void Clamps_out_of_range_values()
    {
        var store = new SettingsStore(this.directory);
        Directory.CreateDirectory(this.directory);
        File.WriteAllText(store.FilePath, """
            {
              "RefreshSeconds": 1,
              "Scale": 99,
              "OpacityPercent": 0,
              "StaleWarningMinutes": 60,
              "StaleUrgentMinutes": 10,
              "LowMgDl": 300
            }
            """);

        var s = store.Load();
        Assert.Equal(AppSettings.MinRefreshSeconds, s.RefreshSeconds);
        Assert.Equal(AppSettings.MaxScale, s.Scale);
        Assert.Equal(AppSettings.MinOpacityPercent, s.OpacityPercent);
        Assert.True(s.StaleUrgentMinutes > s.StaleWarningMinutes);
        Assert.Equal(RangeThresholds.Default, s.Thresholds); // out-of-order limits reset
    }

    [Fact]
    public void Keeps_the_display_choices()
    {
        var store = new SettingsStore(this.directory);
        store.Save(new AppSettings { ShowDelta = true, ShowAge = true, ShowGraph = true, GraphHours = 5, TrayIcon = TrayIconStyle.Value, CornerRadiusPercent = 0 });

        var loaded = store.Load();

        Assert.True(loaded.ShowDelta && loaded.ShowAge && loaded.ShowGraph);
        Assert.Equal(5, loaded.GraphHours);
        Assert.Equal(TrayIconStyle.Value, loaded.TrayIcon);
        Assert.Equal(0, loaded.CornerRadiusPercent);
        Assert.Equal(5, loaded.DisplayOptions.GraphHours);
    }

    [Fact]
    public void Clamps_display_choices()
    {
        var settings = new AppSettings { GraphHours = 99, TrayIcon = (TrayIconStyle)42, CornerRadiusPercent = 80 }.Normalize();
        Assert.Equal(AppSettings.MaxGraphHours, settings.GraphHours);
        Assert.Equal(TrayIconStyle.Arrow, settings.TrayIcon);
        Assert.Equal(50, settings.CornerRadiusPercent);

        settings = new AppSettings { GraphHours = -3, CornerRadiusPercent = -1 }.Normalize();
        Assert.Equal(AppSettings.MinGraphHours, settings.GraphHours);
        Assert.Equal(0, settings.CornerRadiusPercent);
    }

    [Fact]
    public void The_graph_is_off_unless_chosen()
    {
        Assert.Equal(0, new AppSettings { GraphHours = 4 }.DisplayOptions.GraphHours);
    }
}
