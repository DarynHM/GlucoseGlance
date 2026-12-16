namespace GlucoseGlance.Settings;

/// <summary>What the notification area icon shows, in the colour of the reading.</summary>
public enum TrayIconStyle
{
    /// <summary>The trend arrow (a dash when there's no trend).</summary>
    Arrow,

    /// <summary>The value itself, e.g. "6.5".</summary>
    Value,

    /// <summary>A plain coloured dot.</summary>
    Dot,
}
