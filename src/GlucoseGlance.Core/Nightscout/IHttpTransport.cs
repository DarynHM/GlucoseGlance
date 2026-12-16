namespace GlucoseGlance.Nightscout;

/// <summary>A completed HTTP response.</summary>
/// <param name="StatusCode">The HTTP status code.</param>
/// <param name="Body">The response body (already size-limited by the transport).</param>
public sealed record HttpResult(int StatusCode, byte[] Body);

/// <summary>
/// The small slice of HTTP that GlucoseGlance needs. The Windows app implements it with
/// WinHTTP; tests use a fake.
/// </summary>
/// <remarks>
/// Implementations must: use TLS 1.2 or newer for https, never follow redirects, send the
/// bearer token only in the Authorization header, and refuse bodies over
/// <see cref="MaxBodyBytes"/>. Network failures are reported as <see cref="HttpTransportException"/>.
/// </remarks>
public interface IHttpTransport : IDisposable
{
    public const int MaxBodyBytes = 256 * 1024;

    HttpResult Fetch(Uri url, string? bearerToken);
}

/// <summary>The request could not be completed (no connection, timeout, TLS failure, body too large).</summary>
public sealed class HttpTransportException : Exception
{
    public HttpTransportException()
    {
    }

    public HttpTransportException(string message)
        : base(message)
    {
    }

    public HttpTransportException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
