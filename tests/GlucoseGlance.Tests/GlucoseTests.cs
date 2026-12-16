using System.Globalization;
using GlucoseGlance.Glucose;

namespace GlucoseGlance.Tests;

public class GlucoseTests
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    [Theory]
    [InlineData(117, GlucoseUnit.MmolL, "6.5")]
    [InlineData(117, GlucoseUnit.MgDl, "117")]
    [InlineData(99.5, GlucoseUnit.MgDl, "100")]
    [InlineData(54, GlucoseUnit.MmolL, "3.0")]
    public void Formats_values(double mgDl, GlucoseUnit unit, string expected) =>
        Assert.Equal(expected, GlucoseFormat.Value(mgDl, unit, Invariant));

    [Fact]
    public void Formats_values_with_the_users_decimal_separator() =>
        Assert.Equal("6,5", GlucoseFormat.Value(117, GlucoseUnit.MmolL, new CultureInfo("nb-NO")));

    [Theory]
    [InlineData(5.4, GlucoseUnit.MmolL, "+0.3")]
    [InlineData(-9, GlucoseUnit.MmolL, "-0.5")]
    [InlineData(-0.5, GlucoseUnit.MmolL, "+0.0")] // rounds to zero: never "-0.0"
    [InlineData(-12, GlucoseUnit.MgDl, "-12")]
    [InlineData(0, GlucoseUnit.MgDl, "+0")]
    public void Formats_deltas(double deltaMgDl, GlucoseUnit unit, string expected) =>
        Assert.Equal(expected, GlucoseFormat.Delta(deltaMgDl, unit, Invariant));

    [Theory]
    [InlineData(20, "just now")]
    [InlineData(4 * 60, "4 min ago")]
    [InlineData(65 * 60, "1 h 5 min ago")]
    [InlineData(120 * 60, "2 h ago")]
    [InlineData(72 * 3600, "3 days ago")]
    public void Describes_age(int seconds, string expected) =>
        Assert.Equal(expected, GlucoseFormat.Age(TimeSpan.FromSeconds(seconds)));

    [Theory]
    [InlineData(40, GlucoseLevel.UrgentLow)]
    [InlineData(54, GlucoseLevel.UrgentLow)]
    [InlineData(65, GlucoseLevel.Low)]
    [InlineData(110, GlucoseLevel.InRange)]
    [InlineData(180, GlucoseLevel.High)]
    [InlineData(260, GlucoseLevel.UrgentHigh)]
    public void Classifies_against_default_thresholds(double mgDl, GlucoseLevel expected) =>
        Assert.Equal(expected, RangeThresholds.Default.Classify(mgDl));

    [Fact]
    public void Thresholds_must_be_in_order()
    {
        Assert.True(RangeThresholds.Default.IsValid);
        Assert.False(new RangeThresholds(70, 54, 180, 250).IsValid);
        Assert.False(new RangeThresholds(0, 70, 180, 250).IsValid);
    }

    [Theory]
    [InlineData("DoubleUp", Trend.DoubleUp)]
    [InlineData("fortyfivedown", Trend.FortyFiveDown)]
    [InlineData("NOT COMPUTABLE", Trend.NotComputable)]
    [InlineData("RATE OUT OF RANGE", Trend.RateOutOfRange)]
    [InlineData("NONE", Trend.Unknown)]
    [InlineData(null, Trend.Unknown)]
    public void Parses_trends(string? direction, Trend expected) =>
        Assert.Equal(expected, TrendInfo.Parse(direction));

    [Fact]
    public void Only_real_directions_have_arrows()
    {
        Assert.True(TrendInfo.TryGetArrow(Trend.DoubleDown, out var angle, out var count));
        Assert.Equal(-90f, angle);
        Assert.Equal(2, count);
        Assert.False(TrendInfo.TryGetArrow(Trend.NotComputable, out _, out _));
        Assert.False(TrendInfo.TryGetArrow(Trend.Unknown, out _, out _));
    }
}
