using System.ComponentModel;
using System.Runtime.InteropServices;
using static GlucoseGlance.Windows.Advapi32;

namespace GlucoseGlance.Windows;

/// <summary>
/// Keeps the Nightscout access token in Windows Credential Manager, encrypted by Windows for
/// the current user and stored only on this computer (it does not roam).
/// </summary>
internal static unsafe class CredentialStore
{
    private static readonly string Target = AppInfo.DataName + "/Nightscout";
    private const string UserName = "GlucoseGlance";
    private const int MaxTokenChars = 1024;

    public static string? ReadToken()
    {
        if (!CredRead(Target, CRED_TYPE_GENERIC, 0, out var pointer))
        {
            var error = Marshal.GetLastPInvokeError();
            if (error == ERROR_NOT_FOUND)
            {
                return null;
            }
            throw new Win32Exception(error);
        }
        try
        {
            var credential = (CREDENTIALW*)pointer;
            var size = (int)credential->CredentialBlobSize;
            if (size == 0 || credential->CredentialBlob == 0)
            {
                return null;
            }
            return new string((char*)credential->CredentialBlob, 0, size / sizeof(char));
        }
        finally
        {
            CredFree(pointer);
        }
    }

    public static void WriteToken(string token)
    {
        ArgumentException.ThrowIfNullOrEmpty(token);
        if (token.Length > MaxTokenChars)
        {
            throw new ArgumentException("The token is too long.", nameof(token));
        }
        fixed (char* target = Target)
        fixed (char* user = UserName)
        fixed (char* blob = token)
        {
            var credential = new CREDENTIALW
            {
                Type = CRED_TYPE_GENERIC,
                TargetName = (nint)target,
                UserName = (nint)user,
                CredentialBlob = (nint)blob,
                CredentialBlobSize = (uint)(token.Length * sizeof(char)),
                Persist = CRED_PERSIST_LOCAL_MACHINE,
            };
            if (!CredWrite(credential, 0))
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError());
            }
        }
    }

    public static void DeleteToken()
    {
        if (!CredDelete(Target, CRED_TYPE_GENERIC, 0))
        {
            var error = Marshal.GetLastPInvokeError();
            if (error != ERROR_NOT_FOUND)
            {
                throw new Win32Exception(error);
            }
        }
    }
}
