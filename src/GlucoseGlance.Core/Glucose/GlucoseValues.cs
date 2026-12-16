using System.Globalization;

namespace GlucoseGlance.Glucose;

public enum GlucoseUnit
{
    MmolL,
    MgDl,
}

/// <summary>One CGM reading. Values are always held in mg/dL, as Nightscout stores them.</summary>
public sealed record GlucoseReading(double MgDl, DateTimeOffset Time, Trend Trend, double? DeltaMgDl);

/// <summary>One reading in the history used for the graph.</summary>
public sealed record GlucosePoint(DateTimeOffset Time, double MgDl);

/// <summary>The newest reading plus recent history (oldest first) for the graph.</summary>
public sealed record GlucoseSnapshot(GlucoseReading? Latest, IReadOnlyList<GlucosePoint> History);

public enum GlucoseLevel
{
    UrgentLow,
    Low,
    InRange,
    High,
    UrgentHigh,
}

/// <summary>Alarm limits in mg/dL.</summary>
public sealed record RangeThresholds(double UrgentLowMgDl, double LowMgDl, double HighMgDl, double UrgentHighMgDl)
{
    public static RangeThresholds Default { get; } = new(54, 70, 180, 250);

    public bool IsValid =>
        this.UrgentLowMgDl > 0 &&
        this.UrgentLowMgDl < this.LowMgDl &&
        this.LowMgDl < this.HighMgDl &&
        this.HighMgDl < this.UrgentHighMgDl;

    public GlucoseLevel Classify(double mgDl) =>
        mgDl <= this.UrgentLowMgDl ? GlucoseLevel.UrgentLow :
        mgDl <= this.LowMgDl ? GlucoseLevel.Low :
        mgDl >= this.UrgentHighMgDl ? GlucoseLevel.UrgentHigh :
        mgDl >= this.HighMgDl ? GlucoseLevel.High :
        GlucoseLevel.InRange;
}

public static class GlucoseFormat
{
    /// <summary>The conversion factor Nightscout itself uses.</summary>
    public const double MgDlPerMmolL = 18.0;

    public static double ToUnit(double mgDl, GlucoseUnit unit) =>
        unit == GlucoseUnit.MmolL ? mgDl / MgDlPerMmolL : mgDl;

    public static double FromUnit(double value, GlucoseUnit unit) =>
        unit == GlucoseUnit.MmolL ? value * MgDlPerMmolL : value;

    public static string UnitLabel(GlucoseUnit unit) => unit == GlucoseUnit.MmolL ? "mmol/L" : "mg/dL";

    /// <summary>"6.5" in mmol/L, "117" in mg/dL.</summary>
    public static string Value(double mgDl, GlucoseUnit unit, IFormatProvider provider)
    {
        return unit == GlucoseUnit.MmolL
            ? Math.Round(mgDl / MgDlPerMmolL, 1, MidpointRounding.AwayFromZero).ToString("0.0", provider)
            : Math.Round(mgDl, MidpointRounding.AwayFromZero).ToString("0", provider);
    }

    /// <summary>"+0.3" or "-12"; a change that rounds to zero shows as "+0.0" / "+0".</summary>
    public static string Delta(double deltaMgDl, GlucoseUnit unit, IFormatProvider provider)
    {
        var decimals = unit == GlucoseUnit.MmolL ? 1 : 0;
        var value = Math.Round(ToUnit(deltaMgDl, unit), decimals, MidpointRounding.AwayFromZero);
        if (value == 0)
        {
            value = 0; // avoid "-0.0"
        }
        var text = Math.Abs(value).ToString(decimals == 1 ? "0.0" : "0", provider);
        return (value < 0 ? "-" : "+") + text;
    }

    /// <summary>"just now", "4 min ago", "1 h 5 min ago".</summary>
    /// <summary>A compact age for the box: "now", "4 min", "1 h 5 min", "3 d".</summary>
    public static string ShortAge(TimeSpan age)
    {
        if (age < TimeSpan.FromMinutes(1))
        {
            return "now";
        }
        var minutes = (int)age.TotalMinutes;
        if (minutes < 60)
        {
            return $"{minutes} min";
        }
        var hours = minutes / 60;
        if (hours >= 48)
        {
            return $"{hours / 24} d";
        }
        return minutes % 60 == 0 ? $"{hours} h" : $"{hours} h {minutes % 60} min";
    }

    public static string Age(TimeSpan age)
    {
        if (age < TimeSpan.FromMinutes(1))
        {
            return "just now";
        }
        var minutes = (int)age.TotalMinutes;
        if (minutes < 60)
        {
            return $"{minutes} min ago";
        }
        var hours = minutes / 60;
        if (hours >= 48)
        {
            return $"{hours / 24} days ago";
        }
        return minutes % 60 == 0 ? $"{hours} h ago" : $"{hours} h {minutes % 60} min ago";
    }
}
