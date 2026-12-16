using System.Globalization;
using GlucoseGlance.Glucose;

namespace GlucoseGlance.Tests;

public class DisplayStateTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 16, 12, 0, 0, TimeSpan.Zero);
    private static readonly DisplayOptions Options = new(GlucoseUnit.MmolL, RangeThresholds.Default, 15, 30);

    private static DisplayState Build(GlucoseReading? reading, string? error = null) =>
        DisplayStateBuilder.Build(reading, error, Options, Now, CultureInfo.InvariantCulture);

    private static GlucoseReading Reading(double mgDl, int minutesAgo, Trend trend = Trend.Flat, double? delta = 2) =>
        new(mgDl, Now.AddMinutes(-minutesAgo), trend, delta);

    [Fact]
    public void Shows_value_arrow_and_details_for_a_fresh_reading()
    {
        var state = Build(Reading(117, 3, Trend.FortyFiveUp, 5.4));
        Assert.Equal("6.5", state.Text);
        Assert.Equal(Trend.FortyFiveUp, state.Trend);
        Assert.Equal(DisplayTone.Normal, state.Tone);
        Assert.Equal("6.5 mmol/L ↗  +0.3, 3 min ago", state.Tooltip);
        Assert.False(state.IsUrgent);
    }

    [Theory]
    [InlineData(65, DisplayTone.Warning, false)]
    [InlineData(200, DisplayTone.Warning, false)]
    [InlineData(50, DisplayTone.Urgent, true)]
    [InlineData(300, DisplayTone.Urgent, true)]
    public void Colours_by_range(double mgDl, DisplayTone tone, bool urgent)
    {
        var state = Build(Reading(mgDl, 1));
        Assert.Equal(tone, state.Tone);
        Assert.Equal(urgent, state.IsUrgent);
    }

    [Fact]
    public void Old_readings_are_never_shown_as_current()
    {
        var warning = Build(Reading(117, 20));
        Assert.Equal("Stale", warning.Text);
        Assert.Equal(Trend.Unknown, warning.Trend);
        Assert.Equal(DisplayTone.Warning, warning.Tone);
        Assert.False(warning.IsUrgent);
        Assert.Contains("20 min ago", warning.Tooltip, StringComparison.Ordinal);

        var urgent = Build(Reading(117, 45));
        Assert.Equal("Stale", urgent.Text);
        Assert.Equal(DisplayTone.Urgent, urgent.Tone);
        Assert.True(urgent.IsUrgent);
    }

    [Fact]
    public void Without_a_reading_shows_NA_with_the_error()
    {
        var state = Build(null, "Couldn't reach Nightscout: the connection timed out");
        Assert.Equal("N/A", state.Text);
        Assert.Equal(DisplayTone.Neutral, state.Tone);
        Assert.Contains("timed out", state.Tooltip, StringComparison.Ordinal);
    }

    [Fact]
    public void A_failed_update_keeps_a_fresh_reading_and_says_so()
    {
        var state = Build(Reading(117, 2), "Nightscout returned an error (HTTP 500).");
        Assert.Equal("6.5", state.Text);
        Assert.Contains("update failed", state.Tooltip, StringComparison.Ordinal);
    }

    [Fact]
    public void Shows_no_details_or_graph_unless_asked()
    {
        var state = DisplayStateBuilder.Build(Reading(117, 3), null, Options, Now, CultureInfo.InvariantCulture, [new(Now, 117)]);
        Assert.Equal("", state.Details);
        Assert.Null(state.Graph);
    }

    [Theory]
    [InlineData(true, false, "+0.3")]
    [InlineData(false, true, "3 min")]
    [InlineData(true, true, "+0.3 · 3 min")]
    public void Shows_the_chosen_details(bool delta, bool age, string expected)
    {
        var options = Options with { ShowDelta = delta, ShowAge = age };
        var state = DisplayStateBuilder.Build(Reading(117, 3, delta: 5.4), null, options, Now, CultureInfo.InvariantCulture);
        Assert.Equal(expected, state.Details);
    }

    [Fact]
    public void Stale_readings_show_their_age_but_not_their_change()
    {
        var options = Options with { ShowDelta = true, ShowAge = true };
        var state = DisplayStateBuilder.Build(Reading(117, 42, delta: 5.4), null, options, Now, CultureInfo.InvariantCulture);
        Assert.Equal("Stale", state.Text);
        Assert.Equal("42 min", state.Details);
    }

    [Fact]
    public void The_graph_holds_only_readings_inside_its_window()
    {
        var options = Options with { GraphHours = 1 };
        GlucosePoint[] history = [new(Now.AddMinutes(-90), 100), new(Now.AddMinutes(-30), 110), new(Now.AddMinutes(-5), 117)];

        var state = DisplayStateBuilder.Build(Reading(117, 5), null, options, Now, CultureInfo.InvariantCulture, history);

        Assert.NotNull(state.Graph);
        Assert.Equal([110.0, 117.0], state.Graph.Points.Select(p => p.MgDl));
        Assert.Equal(Now.AddHours(-1), state.Graph.From);
        Assert.Equal(Now, state.Graph.To);
    }

    [Theory]
    [InlineData(30, "now")]
    [InlineData(4 * 60, "4 min")]
    [InlineData(65 * 60, "1 h 5 min")]
    [InlineData(72 * 3600, "3 d")]
    public void Short_ages(int seconds, string expected) =>
        Assert.Equal(expected, GlucoseFormat.ShortAge(TimeSpan.FromSeconds(seconds)));

    [Fact]
    public void A_reading_from_the_future_counts_as_just_now()
    {
        var state = Build(Reading(117, -2));
        Assert.Equal("6.5", state.Text);
        Assert.Contains("just now", state.Tooltip, StringComparison.Ordinal);
    }
}
