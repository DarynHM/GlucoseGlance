namespace GlucoseGlance.Glucose;

public enum DisplayTone
{
    Neutral,
    Normal,
    Warning,
    Urgent,
}

public sealed record DisplayOptions(
    GlucoseUnit Unit,
    RangeThresholds Thresholds,
    int StaleWarningMinutes,
    int StaleUrgentMinutes);

/// <summary>What the floating window and tray icon should show.</summary>
/// <param name="Text">The big text: a value such as "6.5", or "Stale" / "N/A".</param>
/// <param name="Trend">The arrow to draw next to the text.</param>
/// <param name="Tone">Colour of the text and tray icon.</param>
/// <param name="Tooltip">Longer description for the tray icon tooltip.</param>
/// <param name="IsUrgent">True when an urgent alarm should sound.</param>
public sealed record DisplayState(string Text, Trend Trend, DisplayTone Tone, string Tooltip, bool IsUrgent)
{
    public static DisplayState NotConfigured { get; } =
        new("N/A", Trend.Unknown, DisplayTone.Neutral, "GlucoseGlance: open Settings to connect to Nightscout", false);
}

public static class DisplayStateBuilder
{
    /// <summary>
    /// Works out what to show from the latest reading (if any), the last error (if the most
    /// recent update failed) and the current time. Old readings are never shown as current:
    /// once a reading is older than the stale limits the window says "Stale" instead.
    /// </summary>
    public static DisplayState Build(
        GlucoseReading? reading, string? error, DisplayOptions options, DateTimeOffset now, IFormatProvider provider)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (reading is null)
        {
            var tip = error is null ? "GlucoseGlance: waiting for the first reading" : "GlucoseGlance: " + error;
            return new DisplayState("N/A", Trend.Unknown, DisplayTone.Neutral, tip, false);
        }

        var age = now - reading.Time;
        if (age < TimeSpan.Zero)
        {
            age = TimeSpan.Zero; // clocks a little out of step
        }

        var value = GlucoseFormat.Value(reading.MgDl, options.Unit, provider);
        var arrow = TrendInfo.Symbol(reading.Trend);
        var summary = $"{value} {GlucoseFormat.UnitLabel(options.Unit)}";
        if (arrow.Length > 0)
        {
            summary += " " + arrow;
        }
        if (reading.DeltaMgDl is double delta)
        {
            summary += "  " + GlucoseFormat.Delta(delta, options.Unit, provider);
        }
        summary += ", " + GlucoseFormat.Age(age);
        var failed = error is null ? "" : " (update failed: " + error + ")";

        if (age >= TimeSpan.FromMinutes(options.StaleUrgentMinutes))
        {
            return new DisplayState("Stale", Trend.Unknown, DisplayTone.Urgent, "No new readings. Last: " + summary + failed, true);
        }
        if (age >= TimeSpan.FromMinutes(options.StaleWarningMinutes))
        {
            return new DisplayState("Stale", Trend.Unknown, DisplayTone.Warning, "No new readings. Last: " + summary + failed, false);
        }

        var tone = options.Thresholds.Classify(reading.MgDl) switch
        {
            GlucoseLevel.UrgentLow or GlucoseLevel.UrgentHigh => DisplayTone.Urgent,
            GlucoseLevel.Low or GlucoseLevel.High => DisplayTone.Warning,
            _ => DisplayTone.Normal,
        };
        return new DisplayState(value, reading.Trend, tone, summary + failed, tone == DisplayTone.Urgent);
    }
}
