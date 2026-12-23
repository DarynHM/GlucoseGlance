namespace GlucoseGlance.Glucose;

/// <summary>
/// Silences the alarm sound for a while. An urgent low is the exception: it ends a snooze that
/// was started for anything else (a high, stale data, or no alarm at all). Only a snooze started
/// while an urgent low is showing silences urgent lows.
/// </summary>
public sealed class AlarmSnooze
{
    private bool coversUrgentLow;

    /// <summary>When the snooze ends; in the past when there is none.</summary>
    public DateTimeOffset Until { get; private set; }

    public bool IsActive(DateTimeOffset now) => now < this.Until;

    /// <param name="urgentLow">True if an urgent low was showing when the user chose to snooze.</param>
    public void Start(TimeSpan duration, bool urgentLow, DateTimeOffset now)
    {
        this.Until = now + duration;
        this.coversUrgentLow = urgentLow;
    }

    public void Cancel() => this.Until = default;

    /// <summary>
    /// True if the alarm should sound for this state. Ends the snooze when an urgent low breaks
    /// through it, so the menu offers to snooze the low itself.
    /// </summary>
    public bool ShouldSound(DisplayState state, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (!state.IsUrgent)
        {
            return false;
        }
        if (!this.IsActive(now))
        {
            return true;
        }
        if (state.IsUrgentLow && !this.coversUrgentLow)
        {
            this.Cancel();
            return true;
        }
        return false;
    }
}
