using System.Globalization;
using GlucoseGlance.Glucose;

namespace GlucoseGlance.Tests;

public class AlarmSnoozeTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 23, 12, 0, 0, TimeSpan.Zero);
    private static readonly DisplayState High = State(300);
    private static readonly DisplayState Low = State(50);
    private static readonly DisplayState InRange = State(117);
    private static readonly DisplayState Stale = State(50, minutesAgo: 45);

    private static DisplayState State(double mgDl, int minutesAgo = 1) =>
        DisplayStateBuilder.Build(
            new GlucoseReading(mgDl, Now.AddMinutes(-minutesAgo), Trend.Flat, null), null,
            new DisplayOptions(GlucoseUnit.MmolL, RangeThresholds.Default, 15, 30), Now, CultureInfo.InvariantCulture);

    [Fact]
    public void Only_a_current_urgent_low_counts_as_one()
    {
        Assert.True(Low.IsUrgentLow);
        Assert.False(High.IsUrgentLow);
        Assert.False(InRange.IsUrgentLow);
        Assert.True(Stale.IsUrgent);
        Assert.False(Stale.IsUrgentLow); // the last value was low, but it's too old to go by
    }

    [Fact]
    public void Without_a_snooze_every_urgent_state_sounds()
    {
        var snooze = new AlarmSnooze();
        Assert.True(snooze.ShouldSound(High, Now));
        Assert.True(snooze.ShouldSound(Low, Now));
        Assert.True(snooze.ShouldSound(Stale, Now));
        Assert.False(snooze.ShouldSound(InRange, Now));
    }

    [Fact]
    public void An_urgent_low_breaks_through_and_ends_a_snooze_started_for_something_else()
    {
        var snooze = new AlarmSnooze();
        snooze.Start(TimeSpan.FromHours(2), urgentLow: false, Now);
        Assert.False(snooze.ShouldSound(High, Now.AddMinutes(5)));
        Assert.False(snooze.ShouldSound(Stale, Now.AddMinutes(10)));
        Assert.False(snooze.ShouldSound(InRange, Now.AddMinutes(15)));
        Assert.True(snooze.IsActive(Now.AddMinutes(15)));

        Assert.True(snooze.ShouldSound(Low, Now.AddMinutes(20)));
        Assert.False(snooze.IsActive(Now.AddMinutes(20)));
        Assert.True(snooze.ShouldSound(Low, Now.AddMinutes(21)));
    }

    [Fact]
    public void Snoozing_during_an_urgent_low_silences_it_until_the_snooze_ends()
    {
        var snooze = new AlarmSnooze();
        snooze.Start(TimeSpan.FromMinutes(30), urgentLow: true, Now);
        Assert.False(snooze.ShouldSound(Low, Now.AddMinutes(1)));
        Assert.False(snooze.ShouldSound(High, Now.AddMinutes(29)));
        Assert.True(snooze.ShouldSound(Low, Now.AddMinutes(30)));
    }

    [Fact]
    public void A_new_snooze_replaces_the_old_one_and_cancel_ends_it()
    {
        var snooze = new AlarmSnooze();
        snooze.Start(TimeSpan.FromHours(2), urgentLow: true, Now);
        snooze.Start(TimeSpan.FromHours(2), urgentLow: false, Now);
        Assert.True(snooze.ShouldSound(Low, Now));

        snooze.Start(TimeSpan.FromHours(2), urgentLow: true, Now);
        snooze.Cancel();
        Assert.False(snooze.IsActive(Now));
        Assert.True(snooze.ShouldSound(Low, Now));
    }
}
