using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using GlucoseGlance.Glucose;

namespace GlucoseGlance.Nightscout;

/// <summary>
/// Reads the latest glucose value from a Nightscout site.
/// </summary>
/// <remarks>
/// Authentication follows Nightscout's token flow: the long-lived access token is exchanged
/// for a short-lived session token (JWT) at /api/v2/authorization/request, and only the JWT is
/// sent with data requests, in the Authorization header. The access token itself is therefore
/// sent rarely (about once per session-token lifetime) and never as a query parameter. Older
/// servers without that endpoint get the access token as a bearer token instead.
/// Calls are synchronous and meant to run on a background thread.
/// </remarks>
public sealed class NightscoutClient
{
    private static readonly TimeSpan MaxDeltaGap = TimeSpan.FromMinutes(15);

    // Nightscout stores CGM error codes (such as 5, "sensor not calibrated", or 10, "???") in the
    // same field as glucose. Everything below 39 mg/dL is a code, never a reading.
    private const double MinGlucoseMgDl = 39;
    private const double MaxGlucoseMgDl = 1000;

    private static readonly TimeSpan SessionRenewMargin = TimeSpan.FromMinutes(5);

    private readonly IHttpTransport http;
    private readonly string? accessToken;
    private readonly Func<DateTimeOffset> clock;

    private string? sessionToken;
    private DateTimeOffset sessionExpires;
    private bool sendAccessTokenDirectly;

    public NightscoutClient(IHttpTransport http, Uri siteUri, string? accessToken, Func<DateTimeOffset>? clock = null)
    {
        ArgumentNullException.ThrowIfNull(http);
        ArgumentNullException.ThrowIfNull(siteUri);
        this.http = http;
        this.SiteUri = siteUri;
        this.accessToken = string.IsNullOrWhiteSpace(accessToken) ? null : accessToken.Trim();
        this.clock = clock ?? (() => DateTimeOffset.UtcNow);
    }

    public Uri SiteUri { get; }

    /// <summary>True if the session token grants full admin rights ("*"), which a display app doesn't need.</summary>
    public bool TokenHasAdminRights { get; private set; }

    /// <summary>Returns the newest reading, or null if the site has none.</summary>
    /// <exception cref="NightscoutException">The request failed.</exception>
    public GlucoseReading? GetLatestReading()
    {
        // Error codes are left out by the server, so a run of them can't hide the last real reading
        var entries = this.GetJson("api/v1/entries/sgv.json?find%5Bsgv%5D%5B%24gte%5D=39&count=2", NightscoutJsonContext.Default.NightscoutEntryArray);
        return ToReading(entries);
    }

    /// <summary>The longest graph history the client keeps.</summary>
    public const int MaxHistoryHours = 6;

    // Enough for 1-minute CGM data over the whole window
    private const int MaxHistoryEntries = (MaxHistoryHours * 60) + 10;

    private readonly List<GlucosePoint> history = []; // oldest first
    private DateTimeOffset historyStart = DateTimeOffset.MaxValue;
    private Trend newestTrend;

    /// <summary>
    /// Returns the newest reading and the readings of the last <paramref name="window"/>
    /// (oldest first), for the graph. The history is kept between calls and only readings newer
    /// than the newest one already held are downloaded, so after the first call each refresh
    /// fetches about one entry.
    /// </summary>
    /// <exception cref="NightscoutException">The request failed.</exception>
    public GlucoseSnapshot GetSnapshot(TimeSpan window)
    {
        if (window <= TimeSpan.Zero)
        {
            this.history.Clear();
            this.historyStart = DateTimeOffset.MaxValue;
            return new GlucoseSnapshot(this.GetLatestReading(), []);
        }
        if (window > TimeSpan.FromHours(MaxHistoryHours))
        {
            window = TimeSpan.FromHours(MaxHistoryHours);
        }

        var now = this.clock();
        var from = now - window;
        if (from < this.historyStart)
        {
            // First call, or a longer window than before: start over
            this.history.Clear();
            this.historyStart = from;
        }
        var since = this.history.Count > 0 ? this.history[^1].Time : from;
        var url = "api/v1/entries/sgv.json?find%5Bdate%5D%5B%24gt%5D=" +
            since.ToUnixTimeMilliseconds().ToString(System.Globalization.CultureInfo.InvariantCulture) +
            "&count=" + MaxHistoryEntries.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var entries = this.GetJson(url, NightscoutJsonContext.Default.NightscoutEntryArray);

        foreach (var entry in Valid(entries).OrderBy(e => e.Date))
        {
            var time = DateTimeOffset.FromUnixTimeMilliseconds(entry.Date!.Value);
            if (time <= since || (this.history.Count > 0 && time <= this.history[^1].Time))
            {
                continue; // already held, or a duplicate
            }
            this.history.Add(new GlucosePoint(time, entry.Sgv!.Value));
            this.newestTrend = TrendInfo.Parse(entry.Direction);
        }
        this.history.RemoveAll(p => p.Time < from);

        if (this.history.Count == 0)
        {
            // Nothing within the window: still show the last reading (as stale)
            return new GlucoseSnapshot(this.GetLatestReading(), []);
        }

        var latest = this.history[^1];
        double? delta = null;
        if (this.history.Count > 1)
        {
            var previous = this.history[^2];
            var gap = latest.Time - previous.Time;
            if (gap > TimeSpan.Zero && gap <= MaxDeltaGap)
            {
                delta = latest.MgDl - previous.MgDl;
            }
        }
        return new GlucoseSnapshot(
            new GlucoseReading(latest.MgDl, latest.Time, this.newestTrend, delta),
            this.history.ToArray());
    }

    private static IEnumerable<NightscoutEntry> Valid(IEnumerable<NightscoutEntry>? entries)
    {
        const long maxUnixMs = 253_402_300_799_999; // DateTimeOffset.MaxValue
        return entries?.Where(e => e.Sgv is >= MinGlucoseMgDl and < MaxGlucoseMgDl && e.Date is > 0 and < maxUnixMs) ?? [];
    }

    internal static GlucoseReading? ToReading(IEnumerable<NightscoutEntry>? entries)
    {
        var valid = Valid(entries)
            .OrderByDescending(e => e.Date)
            .Take(2)
            .ToList();
        if (valid.Count == 0)
        {
            return null;
        }

        var latest = valid[0];
        var time = DateTimeOffset.FromUnixTimeMilliseconds(latest.Date!.Value);
        double? delta = null;
        if (valid.Count > 1)
        {
            var previous = valid[1];
            var gap = time - DateTimeOffset.FromUnixTimeMilliseconds(previous.Date!.Value);
            if (gap > TimeSpan.Zero && gap <= MaxDeltaGap)
            {
                delta = latest.Sgv!.Value - previous.Sgv!.Value;
            }
        }
        return new GlucoseReading(latest.Sgv!.Value, time, TrendInfo.Parse(latest.Direction), delta);
    }

    private T GetJson<T>(string relativeUrl, JsonTypeInfo<T> type)
    {
        var url = new Uri(this.SiteUri, relativeUrl);
        for (var attempt = 0; ; attempt++)
        {
            var hadSession = this.sessionToken is not null;
            var response = this.Send(url, this.GetBearerToken());
            if (response.StatusCode == 401 && attempt == 0 && hadSession)
            {
                // The session token may have been revoked or expired early: get a new one once.
                this.sessionToken = null;
                continue;
            }
            ThrowIfFailed(response);
            return Parse(response, type);
        }
    }

    private string? GetBearerToken()
    {
        if (this.accessToken is null)
        {
            return null; // site readable without a token
        }
        if (this.sendAccessTokenDirectly)
        {
            return this.accessToken;
        }
        if (this.sessionToken is not null && this.clock() < this.sessionExpires)
        {
            return this.sessionToken;
        }

        var url = new Uri(this.SiteUri, "api/v2/authorization/request/" + Uri.EscapeDataString(this.accessToken));
        var response = this.Send(url, bearerToken: null);
        if (response.StatusCode == 404)
        {
            // Older Nightscout without the token exchange endpoint
            this.sendAccessTokenDirectly = true;
            return this.accessToken;
        }
        ThrowIfFailed(response);

        var auth = Parse(response, NightscoutJsonContext.Default.AuthorizationResponse);
        if (string.IsNullOrEmpty(auth.Token))
        {
            throw new NightscoutException(NightscoutErrorKind.Protocol, "Nightscout didn't return a session token.");
        }

        var now = this.clock();
        var expires = auth.Exp is long exp && exp > 0 && exp < 253_402_300_799
            ? DateTimeOffset.FromUnixTimeSeconds(exp)
            : now.AddHours(1);
        var renewAt = expires - SessionRenewMargin;
        this.sessionExpires = renewAt > now ? renewAt : now.AddMinutes(1);
        this.sessionToken = auth.Token;
        this.TokenHasAdminRights = auth.PermissionGroups?.Any(group => group?.Contains("*") == true) == true;
        return this.sessionToken;
    }

    private HttpResult Send(Uri url, string? bearerToken)
    {
        try
        {
            return this.http.Fetch(url, bearerToken);
        }
        catch (HttpTransportException ex)
        {
            throw new NightscoutException(NightscoutErrorKind.Network, "Couldn't reach Nightscout: " + ex.Message, ex);
        }
    }

    private static void ThrowIfFailed(HttpResult response)
    {
        var code = response.StatusCode;
        if (code is >= 200 and < 300)
        {
            return;
        }
        throw code switch
        {
            >= 300 and < 400 => new NightscoutException(
                NightscoutErrorKind.Protocol,
                $"Nightscout redirected the request (HTTP {code}). Enter the site's final https address in Settings."),
            401 or 403 => new NightscoutException(
                NightscoutErrorKind.Unauthorized,
                "Nightscout refused access. Check the access token; it needs the \"readable\" role."),
            404 => new NightscoutException(
                NightscoutErrorKind.NotFound,
                "No Nightscout site was found at this address."),
            _ => new NightscoutException(
                NightscoutErrorKind.Server,
                $"Nightscout returned an error (HTTP {code})."),
        };
    }

    private static T Parse<T>(HttpResult response, JsonTypeInfo<T> type)
    {
        try
        {
            var value = JsonSerializer.Deserialize(response.Body, type);
            return value ?? throw new NightscoutException(NightscoutErrorKind.Protocol, "Nightscout sent an empty response.");
        }
        catch (JsonException ex)
        {
            throw new NightscoutException(NightscoutErrorKind.Protocol, "Nightscout sent data GlucoseGlance couldn't read.", ex);
        }
    }
}
