namespace GlucoseGlance.Glucose;

/// <summary>Direction and speed of change, as reported by the CGM.</summary>
public enum Trend
{
    Unknown,
    DoubleUp,
    SingleUp,
    FortyFiveUp,
    Flat,
    FortyFiveDown,
    SingleDown,
    DoubleDown,
    NotComputable,
    RateOutOfRange,
}

public static class TrendInfo
{
    /// <summary>Parses a Nightscout "direction" value such as "FortyFiveUp".</summary>
    public static Trend Parse(string? direction) => direction?.Trim().ToUpperInvariant() switch
    {
        "DOUBLEUP" => Trend.DoubleUp,
        "SINGLEUP" => Trend.SingleUp,
        "FORTYFIVEUP" => Trend.FortyFiveUp,
        "FLAT" => Trend.Flat,
        "FORTYFIVEDOWN" => Trend.FortyFiveDown,
        "SINGLEDOWN" => Trend.SingleDown,
        "DOUBLEDOWN" => Trend.DoubleDown,
        "NOT COMPUTABLE" => Trend.NotComputable,
        "RATE OUT OF RANGE" => Trend.RateOutOfRange,
        _ => Trend.Unknown,
    };

    /// <summary>A text arrow for tooltips; empty when there is no usable direction.</summary>
    public static string Symbol(Trend trend) => trend switch
    {
        Trend.DoubleUp => "⇈",
        Trend.SingleUp => "↑",
        Trend.FortyFiveUp => "↗",
        Trend.Flat => "→",
        Trend.FortyFiveDown => "↘",
        Trend.SingleDown => "↓",
        Trend.DoubleDown => "⇊",
        _ => "",
    };

    /// <summary>
    /// Angle of the arrow in degrees (counter-clockwise from pointing right) and how many
    /// arrows to draw. Returns false when there is no arrow to draw.
    /// </summary>
    public static bool TryGetArrow(Trend trend, out float angle, out int count)
    {
        (angle, count) = trend switch
        {
            Trend.DoubleUp => (90f, 2),
            Trend.SingleUp => (90f, 1),
            Trend.FortyFiveUp => (45f, 1),
            Trend.Flat => (0f, 1),
            Trend.FortyFiveDown => (-45f, 1),
            Trend.SingleDown => (-90f, 1),
            Trend.DoubleDown => (-90f, 2),
            _ => (0f, 0),
        };
        return count > 0;
    }
}
