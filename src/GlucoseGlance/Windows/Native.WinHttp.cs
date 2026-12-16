using System.Runtime.InteropServices;

namespace GlucoseGlance.Windows;

/// <summary>WinHTTP: Windows' own HTTP stack, kept up to date by Windows Update.</summary>
internal static unsafe partial class WinHttp
{
    private const string Dll = "winhttp.dll";

    public const uint WINHTTP_ACCESS_TYPE_AUTOMATIC_PROXY = 4;
    public const uint WINHTTP_FLAG_SECURE = 0x00800000;
    public const uint WINHTTP_FLAG_REFRESH = 0x00000100;

    public const uint WINHTTP_OPTION_DISABLE_FEATURE = 63;
    public const uint WINHTTP_OPTION_SECURE_PROTOCOLS = 84;
    public const uint WINHTTP_OPTION_REDIRECT_POLICY = 88;
    public const uint WINHTTP_OPTION_DECOMPRESSION = 118;

    public const uint WINHTTP_DISABLE_COOKIES = 0x00000001;
    public const uint WINHTTP_DISABLE_REDIRECTS = 0x00000002;
    public const uint WINHTTP_DISABLE_AUTHENTICATION = 0x00000004;
    public const uint WINHTTP_OPTION_REDIRECT_POLICY_NEVER = 0;
    public const uint WINHTTP_FLAG_SECURE_PROTOCOL_TLS1_2 = 0x00000800;
    public const uint WINHTTP_FLAG_SECURE_PROTOCOL_TLS1_3 = 0x00002000;
    public const uint WINHTTP_DECOMPRESSION_FLAG_ALL = 0x00000003;

    public const uint WINHTTP_ADDREQ_FLAG_ADD = 0x20000000;
    public const uint WINHTTP_ADDREQ_FLAG_REPLACE = 0x80000000;

    public const uint WINHTTP_QUERY_STATUS_CODE = 19;
    public const uint WINHTTP_QUERY_FLAG_NUMBER = 0x20000000;

    [LibraryImport(Dll, SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    public static partial nint WinHttpOpen(string? agent, uint accessType, string? proxy, string? proxyBypass, uint flags);

    [LibraryImport(Dll, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool WinHttpSetTimeouts(nint handle, int resolveTimeout, int connectTimeout, int sendTimeout, int receiveTimeout);

    [LibraryImport(Dll, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool WinHttpSetOption(nint handle, uint option, ref uint buffer, uint bufferLength);

    [LibraryImport(Dll, SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    public static partial nint WinHttpConnect(nint session, string serverName, ushort port, uint reserved);

    [LibraryImport(Dll, SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    public static partial nint WinHttpOpenRequest(
        nint connect, string verb, string objectName, string? version, string? referrer, nint acceptTypes, uint flags);

    [LibraryImport(Dll, SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool WinHttpAddRequestHeaders(nint request, string headers, uint headersLength, uint modifiers);

    [LibraryImport(Dll, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool WinHttpSendRequest(
        nint request, nint headers, uint headersLength, nint optional, uint optionalLength, uint totalLength, nuint context);

    [LibraryImport(Dll, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool WinHttpReceiveResponse(nint request, nint reserved);

    [LibraryImport(Dll, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool WinHttpQueryHeaders(nint request, uint infoLevel, nint name, ref uint buffer, ref uint bufferLength, nint index);

    [LibraryImport(Dll, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool WinHttpReadData(nint request, byte* buffer, uint bytesToRead, out uint bytesRead);

    [LibraryImport(Dll, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool WinHttpCloseHandle(nint handle);
}
