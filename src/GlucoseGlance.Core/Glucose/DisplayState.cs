namespace GlucoseGlance.Glucose;

public enum DisplayTone
{
    Neutral,
    Normal,
    Warning,
    Urgent,
}

/// <summary>How readings are shown.</summary>
/// <param name="ShowDelta">Show the change since the previous reading under the value.</param>
/// <param name="ShowAge">Show how long ago the reading was taken under the value.</param>
/// <param name="GraphHours">Hours of history to plot under the value; 0 for no graph.</param>
public sealed record DisplayOptions(
    GlucoseUnit Unit,
    RangeThresholds Thresholds,
    int StaleWarningMinutes,
    int StaleUrgentMinutes,
    bool ShowDelta = false,
    bool ShowAge = false,
    int GraphHours = 0);

/// <summary>The readings to plot, all within From..To.</summary>
public sealed record GraphData(IReadOnlyList<GlucosePoint> Points, DateTimeOffset From, DateTimeOffset To, RangeThresholds Thresholds);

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

    /// <summary>True when the current reading is an urgent low (never for a stale one).</summary>
    public bool IsUrgentLow { get; init; }

    /// <summary>Small text under the value (change and/or age); empty when none is wanted.</summary>
    public string Details { get; init; } = "";

    /// <summary>History to plot under the value; null when no graph is wanted or there's no data.</summary>
    public GraphData? Graph { get; init; }
}

public static class DisplayStateBuilder
{
    /// <summary>
    /// Works out what to show from the latest reading (if any), the last error (if the most
    /// recent update failed) and the current time. Old readings are never shown as current:
    /// once a reading is older than the stale limits the window says "Stale" instead.
    /// </summary>
    /// <param name="history">Recent readings, oldest first, for the graph.</param>
    public static DisplayState Build(
        GlucoseReading? reading,
        string? error,
        DisplayOptions options,
        DateTimeOffset now,
        IFormatProvider provider,
        IReadOnlyList<GlucosePoint>? history = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        var graph = BuildGraph(history, options, now);

        if (reading is null)
        {
            var tip = error is null ? "GlucoseGlance: waiting for the first reading" : "GlucoseGlance: " + error;
            return new DisplayState("N/A", Trend.Unknown, DisplayTone.Neutral, tip, false) { Graph = graph };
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
        string? delta = reading.DeltaMgDl is double d ? GlucoseFormat.Delta(d, options.Unit, provider) : null;
        if (delta is not null)
        {
            summary += "  " + delta;
        }
        summary += ", " + GlucoseFormat.Age(age);
        var failed = error is null ? "" : " (update failed: " + error + ")";
        var shortAge = options.ShowAge ? GlucoseFormat.ShortAge(age) : null;

        if (age >= TimeSpan.FromMinutes(options.StaleUrgentMinutes))
        {
            return new DisplayState("Stale", Trend.Unknown, DisplayTone.Urgent, "No new readings. Last: " + summary + failed, true)
            {
                Details = shortAge ?? "",
                Graph = graph,
            };
        }
        if (age >= TimeSpan.FromMinutes(options.StaleWarningMinutes))
        {
            return new DisplayState("Stale", Trend.Unknown, DisplayTone.Warning, "No new readings. Last: " + summary + failed, false)
            {
                Details = shortAge ?? "",
                Graph = graph,
            };
        }

        var level = options.Thresholds.Classify(reading.MgDl);
        var tone = level switch
        {
            GlucoseLevel.UrgentLow or GlucoseLevel.UrgentHigh => DisplayTone.Urgent,
            GlucoseLevel.Low or GlucoseLevel.High => DisplayTone.Warning,
            _ => DisplayTone.Normal,
        };
        var details = string.Join(" · ", new[] { options.ShowDelta ? delta : null, shortAge }.Where(p => p is not null));
        return new DisplayState(value, reading.Trend, tone, summary + failed, tone == DisplayTone.Urgent)
        {
            IsUrgentLow = level == GlucoseLevel.UrgentLow,
            Details = details,
            Graph = graph,
        };
    }

    private static GraphData? BuildGraph(IReadOnlyList<GlucosePoint>? history, DisplayOptions options, DateTimeOffset now)
    {
        if (options.GraphHours <= 0 || history is null)
        {
            return null;
        }
        var from = now - TimeSpan.FromHours(options.GraphHours);
        var points = history.Where(p => p.Time >= from && p.Time <= now + TimeSpan.FromMinutes(5)).ToList();
        return points.Count == 0 ? null : new GraphData(points, from, now, options.Thresholds);
    }
}
