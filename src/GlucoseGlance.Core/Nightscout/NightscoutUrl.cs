using System.Diagnostics.CodeAnalysis;

namespace GlucoseGlance.Nightscout;

public static class NightscoutUrl
{
    /// <summary>
    /// Checks and normalises a Nightscout address typed by the user. Only https is allowed
    /// (plain http only for a server on this computer), and the address may not carry a user
    /// name, password, query or fragment, so secrets never end up in a URL.
    /// </summary>
    /// <returns>True with the site's base address (always ending in "/"), or false with a
    /// message that can be shown to the user.</returns>
    public static bool TryParse(string? input, [NotNullWhen(true)] out Uri? baseUri, [NotNullWhen(false)] out string? error)
    {
        baseUri = null;
        var text = input?.Trim() ?? "";
        if (text.Length == 0)
        {
            error = "Enter your Nightscout address.";
            return false;
        }
        if (!text.Contains("://", StringComparison.Ordinal))
        {
            text = "https://" + text;
        }
        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri) || string.IsNullOrEmpty(uri.Host))
        {
            error = "That isn't a valid web address.";
            return false;
        }
        var isHttps = uri.Scheme == Uri.UriSchemeHttps;
        var isLocalHttp = uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback;
        if (!isHttps && !isLocalHttp)
        {
            error = "The address must start with https:// (plain http is only allowed for a server on this computer).";
            return false;
        }
        if (uri.UserInfo.Length > 0)
        {
            error = "Remove the user name or password from the address. Use an access token instead.";
            return false;
        }
        if (uri.Query.Length > 0 || uri.Fragment.Length > 0)
        {
            error = "Remove everything from ? or # onwards. Put your access token in the token box instead.";
            return false;
        }

        var path = uri.AbsolutePath.TrimEnd('/') + "/";
        baseUri = new UriBuilder(uri.Scheme, uri.Host, uri.Port, path).Uri;
        error = null;
        return true;
    }
}
