using System.Text.Json.Serialization;
using GlucoseGlance.Glucose;

namespace GlucoseGlance.Settings;

/// <summary>
/// User settings, saved as JSON. Holds no secrets: the Nightscout access token is kept in
/// Windows Credential Manager.
/// </summary>
public sealed class AppSettings
{
    public const double MinScale = 0.6;
    public const double MaxScale = 8;
    public const int MinRefreshSeconds = 30;
    public const int MaxRefreshSeconds = 900;
    public const int MinOpacityPercent = 30;
    public const int MinGraphHours = 1;
    public const int MaxGraphHours = Nightscout.NightscoutClient.MaxHistoryHours;
    public const int MinStaleWarningMinutes = 5;
    public const int MaxStaleWarningMinutes = 120;
    public const int MaxStaleUrgentMinutes = 240;
    public const int MaxCornerRadiusPercent = 50;

    public string NightscoutUrl { get; set; } = "";

    public GlucoseUnit Units { get; set; } = GlucoseUnit.MmolL;

    public double UrgentLowMgDl { get; set; } = RangeThresholds.Default.UrgentLowMgDl;

    public double LowMgDl { get; set; } = RangeThresholds.Default.LowMgDl;

    public double HighMgDl { get; set; } = RangeThresholds.Default.HighMgDl;

    public double UrgentHighMgDl { get; set; } = RangeThresholds.Default.UrgentHighMgDl;

    public int StaleWarningMinutes { get; set; } = 15;

    public int StaleUrgentMinutes { get; set; } = 30;

    public int RefreshSeconds { get; set; } = 60;

    public double Scale { get; set; } = 1.0;

    public int OpacityPercent { get; set; } = 92;

    public bool AlwaysOnTop { get; set; } = true;

    public bool ClickThrough { get; set; }

    public bool LockPosition { get; set; }

    public bool SoundAlarms { get; set; } = true;

    /// <summary>An installed font family for the display; empty for the built-in Monaspace Neon.</summary>
    public string FontName { get; set; } = "";

    /// <summary>A font file to use instead; overrides <see cref="FontName"/> when set.</summary>
    public string FontFile { get; set; } = "";

    public bool BoldFont { get; set; }

    /// <summary>Show the change since the previous reading under the value.</summary>
    public bool ShowDelta { get; set; }

    /// <summary>Show how long ago the reading was taken under the value.</summary>
    public bool ShowAge { get; set; }

    /// <summary>Plot recent readings under the value.</summary>
    public bool ShowGraph { get; set; }

    /// <summary>Hours of history in the graph.</summary>
    public int GraphHours { get; set; } = 3;

    public TrayIconStyle TrayIcon { get; set; } = TrayIconStyle.Arrow;

    /// <summary>Corner roundness of the box: 0 is square, 50 is fully round (a pill).</summary>
    public int CornerRadiusPercent { get; set; } = 22;

    /// <summary>Last window position in screen pixels; null until the window is first moved.</summary>
    public int? WindowX { get; set; }

    public int? WindowY { get; set; }

    [JsonIgnore]
    public RangeThresholds Thresholds => new(this.UrgentLowMgDl, this.LowMgDl, this.HighMgDl, this.UrgentHighMgDl);

    [JsonIgnore]
    public DisplayOptions DisplayOptions =>
        new(this.Units, this.Thresholds, this.StaleWarningMinutes, this.StaleUrgentMinutes,
            this.ShowDelta, this.ShowAge, this.ShowGraph ? this.GraphHours : 0);

    public AppSettings Clone() => (AppSettings)this.MemberwiseClone();

    /// <summary>Brings every value into its allowed range, so a hand-edited or damaged file can't break the app.</summary>
    public AppSettings Normalize()
    {
        this.NightscoutUrl = (this.NightscoutUrl ?? "").Trim();
        if (!Enum.IsDefined(this.Units))
        {
            this.Units = GlucoseUnit.MmolL;
        }
        if (!this.Thresholds.IsValid)
        {
            var d = RangeThresholds.Default;
            (this.UrgentLowMgDl, this.LowMgDl, this.HighMgDl, this.UrgentHighMgDl) =
                (d.UrgentLowMgDl, d.LowMgDl, d.HighMgDl, d.UrgentHighMgDl);
        }
        this.StaleWarningMinutes = Math.Clamp(this.StaleWarningMinutes, MinStaleWarningMinutes, MaxStaleWarningMinutes);
        this.StaleUrgentMinutes = Math.Clamp(this.StaleUrgentMinutes, this.StaleWarningMinutes + 1, MaxStaleUrgentMinutes);
        this.RefreshSeconds = Math.Clamp(this.RefreshSeconds, MinRefreshSeconds, MaxRefreshSeconds);
        this.Scale = double.IsFinite(this.Scale) ? Math.Clamp(this.Scale, MinScale, MaxScale) : 1.0;
        this.OpacityPercent = Math.Clamp(this.OpacityPercent, MinOpacityPercent, 100);
        this.GraphHours = Math.Clamp(this.GraphHours, MinGraphHours, MaxGraphHours);
        this.CornerRadiusPercent = Math.Clamp(this.CornerRadiusPercent, 0, MaxCornerRadiusPercent);
        if (!Enum.IsDefined(this.TrayIcon))
        {
            this.TrayIcon = TrayIconStyle.Arrow;
        }
        this.FontName = (this.FontName ?? "").Trim();
        if (!FontRules.IsValidName(this.FontName))
        {
            this.FontName = "";
        }
        this.FontFile = (this.FontFile ?? "").Trim();
        if (this.FontFile.Length > 0 && !FontRules.IsAllowedFile(this.FontFile, out _))
        {
            this.FontFile = "";
        }
        return this;
    }
}
