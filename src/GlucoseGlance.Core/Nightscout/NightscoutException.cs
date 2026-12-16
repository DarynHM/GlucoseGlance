namespace GlucoseGlance.Nightscout;

public enum NightscoutErrorKind
{
    Network,
    Unauthorized,
    NotFound,
    Server,
    Protocol,
}

/// <summary>A failed Nightscout request. The message is written for the user and never contains secrets.</summary>
public sealed class NightscoutException : Exception
{
    public NightscoutException()
    {
    }

    public NightscoutException(string message)
        : base(message)
    {
    }

    public NightscoutException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public NightscoutException(NightscoutErrorKind kind, string message, Exception? innerException = null)
        : base(message, innerException)
    {
        this.Kind = kind;
    }

    public NightscoutErrorKind Kind { get; }
}
