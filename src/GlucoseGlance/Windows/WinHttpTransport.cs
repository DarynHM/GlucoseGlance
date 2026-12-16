using System.Runtime.InteropServices;
using GlucoseGlance.Nightscout;
using static GlucoseGlance.Windows.WinHttp;

namespace GlucoseGlance.Windows;

/// <summary>
/// HTTP over WinHTTP, the HTTP stack built into Windows. TLS is handled by Windows itself
/// (Schannel) and is patched by Windows Update. One session is reused for all requests so
/// connections are kept alive between refreshes.
/// </summary>
internal sealed unsafe class WinHttpTransport : IHttpTransport
{
    private nint session;

    public WinHttpTransport()
    {
        this.session = WinHttpOpen("GlucoseGlance/" + AppInfo.Version, WINHTTP_ACCESS_TYPE_AUTOMATIC_PROXY, null, null, 0);
        if (this.session == 0)
        {
            throw new HttpTransportException(DescribeLastError());
        }
        WinHttpSetTimeouts(this.session, 10_000, 10_000, 15_000, 15_000);
        SetOption(this.session, WINHTTP_OPTION_REDIRECT_POLICY, WINHTTP_OPTION_REDIRECT_POLICY_NEVER);

        // TLS 1.2 and 1.3 only (TLS 1.3 needs Windows 11 or Server 2022; fall back to 1.2 alone)
        if (!SetOption(this.session, WINHTTP_OPTION_SECURE_PROTOCOLS, WINHTTP_FLAG_SECURE_PROTOCOL_TLS1_2 | WINHTTP_FLAG_SECURE_PROTOCOL_TLS1_3))
        {
            SetOption(this.session, WINHTTP_OPTION_SECURE_PROTOCOLS, WINHTTP_FLAG_SECURE_PROTOCOL_TLS1_2);
        }
        SetOption(this.session, WINHTTP_OPTION_DECOMPRESSION, WINHTTP_DECOMPRESSION_FLAG_ALL);
    }

    public HttpResult Fetch(Uri url, string? bearerToken)
    {
        ArgumentNullException.ThrowIfNull(url);
        ObjectDisposedException.ThrowIf(this.session == 0, this);

        var secure = url.Scheme == Uri.UriSchemeHttps;
        if (!secure && !(url.Scheme == Uri.UriSchemeHttp && url.IsLoopback))
        {
            throw new HttpTransportException("only https addresses are allowed");
        }
        if (bearerToken is not null && !IsHeaderSafe(bearerToken))
        {
            throw new HttpTransportException("the token contains characters that can't be sent");
        }

        nint connect = 0;
        nint request = 0;
        try
        {
            connect = WinHttpConnect(this.session, url.IdnHost, (ushort)url.Port, 0);
            ThrowIfZero(connect);

            var flags = WINHTTP_FLAG_REFRESH | (secure ? WINHTTP_FLAG_SECURE : 0);
            request = WinHttpOpenRequest(connect, "GET", url.PathAndQuery, null, null, 0, flags);
            ThrowIfZero(request);

            // No cookies, no redirects, and never answer authentication challenges with Windows credentials
            if (!SetOption(request, WINHTTP_OPTION_DISABLE_FEATURE,
                WINHTTP_DISABLE_COOKIES | WINHTTP_DISABLE_REDIRECTS | WINHTTP_DISABLE_AUTHENTICATION))
            {
                throw new HttpTransportException(DescribeLastError());
            }

            var headers = "Accept: application/json\r\n";
            if (bearerToken is not null)
            {
                headers += "Authorization: Bearer " + bearerToken + "\r\n";
            }
            ThrowIfFalse(WinHttpAddRequestHeaders(request, headers, uint.MaxValue, WINHTTP_ADDREQ_FLAG_ADD | WINHTTP_ADDREQ_FLAG_REPLACE));
            ThrowIfFalse(WinHttpSendRequest(request, 0, 0, 0, 0, 0, 0));
            ThrowIfFalse(WinHttpReceiveResponse(request, 0));

            uint status = 0;
            uint size = sizeof(uint);
            ThrowIfFalse(WinHttpQueryHeaders(request, WINHTTP_QUERY_STATUS_CODE | WINHTTP_QUERY_FLAG_NUMBER, 0, ref status, ref size, 0));

            return new HttpResult((int)status, ReadBody(request));
        }
        finally
        {
            if (request != 0)
            {
                WinHttpCloseHandle(request);
            }
            if (connect != 0)
            {
                WinHttpCloseHandle(connect);
            }
        }
    }

    public void Dispose()
    {
        if (this.session != 0)
        {
            WinHttpCloseHandle(this.session);
            this.session = 0;
        }
    }

    private static byte[] ReadBody(nint request)
    {
        var buffer = new byte[16 * 1024];
        var total = 0;
        while (true)
        {
            if (total == buffer.Length)
            {
                if (buffer.Length >= IHttpTransport.MaxBodyBytes)
                {
                    throw new HttpTransportException("the response was too large");
                }
                Array.Resize(ref buffer, Math.Min(buffer.Length * 2, IHttpTransport.MaxBodyBytes));
            }
            uint read;
            fixed (byte* p = &buffer[total])
            {
                ThrowIfFalse(WinHttpReadData(request, p, (uint)(buffer.Length - total), out read));
            }
            if (read == 0)
            {
                break;
            }
            total += (int)read;
        }
        return buffer.AsSpan(0, total).ToArray();
    }

    /// <summary>Printable ASCII only, so the token can't inject extra HTTP headers.</summary>
    private static bool IsHeaderSafe(string value) => value.Length > 0 && value.All(c => c is > ' ' and <= '~');

    private static bool SetOption(nint handle, uint option, uint value) =>
        WinHttpSetOption(handle, option, ref value, sizeof(uint));

    private static void ThrowIfZero(nint handle)
    {
        if (handle == 0)
        {
            throw new HttpTransportException(DescribeLastError());
        }
    }

    private static void ThrowIfFalse(bool ok)
    {
        if (!ok)
        {
            throw new HttpTransportException(DescribeLastError());
        }
    }

    private static string DescribeLastError()
    {
        var code = Marshal.GetLastPInvokeError();
        return code switch
        {
            12002 => "the connection timed out",
            12007 => "the server name couldn't be found",
            12029 => "couldn't connect to the server",
            12030 => "the connection was dropped",
            12044 => "the server asked for a client certificate",
            12157 or 12175 => "the secure connection failed (certificate or TLS problem)",
            12152 => "the server sent an invalid response",
            _ => $"network error {code}",
        };
    }
}
