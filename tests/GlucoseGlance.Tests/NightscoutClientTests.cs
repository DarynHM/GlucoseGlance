using System.Text;
using GlucoseGlance.Glucose;
using GlucoseGlance.Nightscout;

namespace GlucoseGlance.Tests;

public class NightscoutClientTests
{
    private static readonly Uri Site = new("https://ns.example/");
    private static readonly DateTimeOffset Now = new(2026, 12, 16, 12, 0, 0, TimeSpan.Zero);
    private const string AccessToken = "readable-0123456789abcdef";

    private static string Entries(params (double Sgv, DateTimeOffset Time, string Direction)[] entries) =>
        "[" + string.Join(",", entries.Select(e =>
            $"{{\"_id\":\"x\",\"sgv\":{e.Sgv},\"date\":{e.Time.ToUnixTimeMilliseconds()},\"direction\":\"{e.Direction}\",\"type\":\"sgv\"}}")) + "]";

    private static string Session(string token, DateTimeOffset expires, string permission = "*:*:read") =>
        $"{{\"token\":\"{token}\",\"sub\":\"glance\",\"permissionGroups\":[[\"{permission}\"]],\"iat\":1,\"exp\":{expires.ToUnixTimeSeconds()}}}";

    [Fact]
    public void Exchanges_the_access_token_and_sends_only_the_session_token_with_data_requests()
    {
        using var http = new FakeTransport();
        http.On("api/v2/authorization/request/", _ => (200, Session("jwt-1", Now.AddHours(8))));
        http.On("api/v1/entries/sgv.json", _ => (200, Entries((117, Now.AddMinutes(-3), "FortyFiveUp"), (110, Now.AddMinutes(-8), "Flat"))));
        var client = new NightscoutClient(http, Site, AccessToken, () => Now);

        var reading = client.GetLatestReading();

        Assert.NotNull(reading);
        Assert.Equal(117, reading.MgDl);
        Assert.Equal(Trend.FortyFiveUp, reading.Trend);
        Assert.Equal(7, reading.DeltaMgDl);
        Assert.Equal(Now.AddMinutes(-3), reading.Time);

        var exchange = http.Requests[0];
        Assert.Null(exchange.Bearer);
        Assert.EndsWith("/api/v2/authorization/request/" + AccessToken, exchange.Url.AbsolutePath, StringComparison.Ordinal);

        var data = http.Requests[1];
        Assert.Equal("jwt-1", data.Bearer);
        Assert.DoesNotContain(AccessToken, data.Url.AbsoluteUri, StringComparison.Ordinal);
        Assert.Equal("?find[sgv][$gte]=39&count=2", Uri.UnescapeDataString(data.Url.Query));
        Assert.False(client.TokenHasAdminRights);
    }

    [Fact]
    public void Reuses_the_session_token_until_it_is_about_to_expire()
    {
        var now = Now;
        using var http = new FakeTransport();
        var sessions = 0;
        http.On("api/v2/authorization/request/", _ => (200, Session("jwt-" + ++sessions, now.AddHours(1))));
        http.On("api/v1/entries/sgv.json", _ => (200, Entries((117, now, "Flat"))));
        var client = new NightscoutClient(http, Site, AccessToken, () => now);

        client.GetLatestReading();
        now = now.AddMinutes(30);
        client.GetLatestReading();
        Assert.Equal(1, sessions);

        now = now.AddMinutes(26); // within 5 minutes of expiry
        client.GetLatestReading();
        Assert.Equal(2, sessions);
        Assert.Equal("jwt-2", http.Requests[^1].Bearer);
    }

    [Fact]
    public void Gets_a_new_session_token_once_when_a_saved_one_is_revoked()
    {
        using var http = new FakeTransport();
        var sessions = 0;
        var revoked = false;
        http.On("api/v2/authorization/request/", _ => (200, Session("jwt-" + ++sessions, Now.AddHours(8))));
        http.On("api/v1/entries/sgv.json", r => revoked && r.Bearer == "jwt-1" ? (401, "{}") : (200, Entries((117, Now, "Flat"))));
        var client = new NightscoutClient(http, Site, AccessToken, () => Now);

        Assert.NotNull(client.GetLatestReading());
        revoked = true;
        Assert.NotNull(client.GetLatestReading());
        Assert.Equal(2, sessions);
        Assert.Equal("jwt-2", http.Requests[^1].Bearer);
    }

    [Fact]
    public void Does_not_retry_when_a_brand_new_session_token_is_refused()
    {
        using var http = new FakeTransport();
        var sessions = 0;
        http.On("api/v2/authorization/request/", _ => (200, Session("jwt-" + ++sessions, Now.AddHours(8))));
        http.On("api/v1/entries/sgv.json", _ => (401, "{}"));
        var client = new NightscoutClient(http, Site, AccessToken, () => Now);

        var ex = Assert.Throws<NightscoutException>(client.GetLatestReading);
        Assert.Equal(NightscoutErrorKind.Unauthorized, ex.Kind);
        Assert.Equal(1, sessions);
    }

    [Fact]
    public void Falls_back_to_the_access_token_as_bearer_on_servers_without_the_exchange()
    {
        using var http = new FakeTransport();
        http.On("api/v2/authorization/request/", _ => (404, "Not found"));
        http.On("api/v1/entries/sgv.json", _ => (200, Entries((117, Now, "Flat"))));
        var client = new NightscoutClient(http, Site, AccessToken, () => Now);

        client.GetLatestReading();
        client.GetLatestReading();

        Assert.Equal(AccessToken, http.Requests[1].Bearer);
        Assert.Equal(3, http.Requests.Count); // the exchange is only tried once
        Assert.All(http.Requests.Skip(1), r => Assert.DoesNotContain(AccessToken, r.Url.AbsoluteUri, StringComparison.Ordinal));
    }

    [Fact]
    public void Sends_no_credentials_when_no_token_is_set()
    {
        using var http = new FakeTransport();
        http.On("api/v1/entries/sgv.json", _ => (200, Entries((117, Now, "Flat"))));
        var client = new NightscoutClient(http, Site, accessToken: "  ", () => Now);

        client.GetLatestReading();

        var only = Assert.Single(http.Requests);
        Assert.Null(only.Bearer);
    }

    [Fact]
    public void Flags_tokens_with_admin_rights()
    {
        using var http = new FakeTransport();
        http.On("api/v2/authorization/request/", _ => (200, Session("jwt", Now.AddHours(8), permission: "*")));
        http.On("api/v1/entries/sgv.json", _ => (200, Entries((117, Now, "Flat"))));
        var client = new NightscoutClient(http, Site, AccessToken, () => Now);

        client.GetLatestReading();

        Assert.True(client.TokenHasAdminRights);
    }

    [Theory]
    [InlineData(401, NightscoutErrorKind.Unauthorized)]
    [InlineData(403, NightscoutErrorKind.Unauthorized)]
    [InlineData(404, NightscoutErrorKind.NotFound)]
    [InlineData(500, NightscoutErrorKind.Server)]
    [InlineData(301, NightscoutErrorKind.Protocol)]
    [InlineData(302, NightscoutErrorKind.Protocol)]
    public void Maps_http_errors(int status, NightscoutErrorKind kind)
    {
        using var http = new FakeTransport();
        http.On("api/v1/entries/sgv.json", _ => (status, ""));
        var client = new NightscoutClient(http, Site, null, () => Now);

        var ex = Assert.Throws<NightscoutException>(client.GetLatestReading);
        Assert.Equal(kind, ex.Kind);
    }

    [Fact]
    public void Network_failures_become_nightscout_errors_without_secrets()
    {
        using var http = new FakeTransport();
        http.On("api/v2/authorization/request/", _ => throw new HttpTransportException("the connection timed out"));
        var client = new NightscoutClient(http, Site, AccessToken, () => Now);

        var ex = Assert.Throws<NightscoutException>(client.GetLatestReading);
        Assert.Equal(NightscoutErrorKind.Network, ex.Kind);
        Assert.Contains("timed out", ex.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(AccessToken, ex.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{\"sgv\":5}")] // an object, not a list
    [InlineData("null")]
    public void Rejects_malformed_responses(string body)
    {
        using var http = new FakeTransport();
        http.On("api/v1/entries/sgv.json", _ => (200, body));
        var client = new NightscoutClient(http, Site, null, () => Now);

        var ex = Assert.Throws<NightscoutException>(client.GetLatestReading);
        Assert.Equal(NightscoutErrorKind.Protocol, ex.Kind);
    }

    [Fact]
    public void Rejects_deeply_nested_json()
    {
        var nested = "[" + new string('[', 5000) + new string(']', 5000) + "]";
        using var http = new FakeTransport();
        http.On("api/v1/entries/sgv.json", _ => (200, nested));
        var client = new NightscoutClient(http, Site, null, () => Now);

        var ex = Assert.Throws<NightscoutException>(client.GetLatestReading);
        Assert.Equal(NightscoutErrorKind.Protocol, ex.Kind);
    }

    [Fact]
    public void Returns_null_when_there_are_no_usable_entries()
    {
        using var http = new FakeTransport();
        http.On("api/v1/entries/sgv.json", _ => (200, "[{\"sgv\":0,\"date\":1},{\"direction\":\"Flat\"}]"));
        var client = new NightscoutClient(http, Site, null, () => Now);

        Assert.Null(client.GetLatestReading());
    }

    [Fact]
    public void Leaves_out_the_delta_when_readings_are_far_apart()
    {
        using var http = new FakeTransport();
        http.On("api/v1/entries/sgv.json", _ => (200, Entries((117, Now, "Flat"), (100, Now.AddMinutes(-40), "Flat"))));
        var client = new NightscoutClient(http, Site, null, () => Now);

        Assert.Null(client.GetLatestReading()!.DeltaMgDl);
    }

    [Fact]
    public void Uses_the_newest_entry_even_if_the_server_sends_them_out_of_order()
    {
        using var http = new FakeTransport();
        http.On("api/v1/entries/sgv.json", _ => (200, Entries((100, Now.AddMinutes(-5), "Flat"), (110, Now, "SingleUp"))));
        var client = new NightscoutClient(http, Site, null, () => Now);

        var reading = client.GetLatestReading()!;
        Assert.Equal(110, reading.MgDl);
        Assert.Equal(10, reading.DeltaMgDl);
    }

    [Fact]
    public void Snapshot_downloads_the_window_once_then_only_newer_readings()
    {
        var now = Now;
        var server = new List<(double Sgv, DateTimeOffset Time, string Direction)>
        {
            (100, now.AddMinutes(-200), "Flat"), // outside a 3 h window
            (110, now.AddMinutes(-10), "Flat"),
            (117, now.AddMinutes(-5), "FortyFiveUp"),
        };
        using var http = new FakeTransport();
        http.On("api/v1/entries/sgv.json", r =>
        {
            // Serve what a real server would for find[date][$gt]=since (newest first)
            var since = long.Parse(System.Web.HttpUtility.ParseQueryString(r.Url.Query)["find[date][$gt]"]!, System.Globalization.CultureInfo.InvariantCulture);
            var newer = server.Where(e => e.Time.ToUnixTimeMilliseconds() > since).OrderByDescending(e => e.Time).ToArray();
            return (200, Entries(newer));
        });
        var client = new NightscoutClient(http, Site, null, () => now);

        var first = client.GetSnapshot(TimeSpan.FromHours(3));
        Assert.Equal(2, first.History.Count);
        Assert.Equal(117, first.Latest!.MgDl);
        Assert.Equal(Trend.FortyFiveUp, first.Latest.Trend);
        Assert.Equal(7, first.Latest.DeltaMgDl);
        Assert.Contains("count=370", http.Requests[0].Url.Query, StringComparison.Ordinal);

        now = now.AddMinutes(5);
        server.Add((121, now, "SingleUp"));
        var second = client.GetSnapshot(TimeSpan.FromHours(3));
        Assert.Equal(3, second.History.Count);
        Assert.Equal(121, second.Latest!.MgDl);
        Assert.Equal(Trend.SingleUp, second.Latest.Trend);
        Assert.Equal(4, second.Latest.DeltaMgDl);
        // The second request only asked for readings after the newest one held
        Assert.Contains(now.AddMinutes(-10).ToUnixTimeMilliseconds().ToString(System.Globalization.CultureInfo.InvariantCulture), Uri.UnescapeDataString(http.Requests[1].Url.Query), StringComparison.Ordinal);
    }

    [Fact]
    public void Snapshot_drops_readings_that_leave_the_window()
    {
        var now = Now;
        using var http = new FakeTransport();
        var calls = 0;
        http.On("api/v1/entries/sgv.json", _ => ++calls == 1
            ? (200, Entries((110, now.AddMinutes(-55), "Flat"), (100, now.AddMinutes(-58), "Flat")))
            : (200, "[]"));
        var client = new NightscoutClient(http, Site, null, () => now);

        Assert.Equal(2, client.GetSnapshot(TimeSpan.FromHours(1)).History.Count);
        now = now.AddMinutes(4); // the -58 reading is now 62 minutes old
        var later = client.GetSnapshot(TimeSpan.FromHours(1));
        var only = Assert.Single(later.History);
        Assert.Equal(110, only.MgDl);
        Assert.Null(later.Latest!.DeltaMgDl);
    }

    [Fact]
    public void Snapshot_falls_back_to_the_last_reading_when_the_window_is_empty()
    {
        using var http = new FakeTransport();
        http.On("api/v1/entries/sgv.json", r => r.Url.Query.Contains("count=2", StringComparison.Ordinal)
            ? (200, Entries((117, Now.AddHours(-5), "Flat")))
            : (200, "[]"));
        var client = new NightscoutClient(http, Site, null, () => Now);

        var snapshot = client.GetSnapshot(TimeSpan.FromHours(1));

        Assert.Empty(snapshot.History);
        Assert.Equal(Now.AddHours(-5), snapshot.Latest!.Time); // shown as stale, not as "no data"
    }

    [Fact]
    public void Snapshot_ignores_duplicates_and_invalid_entries()
    {
        using var http = new FakeTransport();
        http.On("api/v1/entries/sgv.json", _ => (200, Entries(
            (117, Now, "Flat"), (117, Now, "Flat"), (0, Now.AddMinutes(-3), "Flat"), (110, Now.AddMinutes(-5), "Flat"))));
        var client = new NightscoutClient(http, Site, null, () => Now);

        var snapshot = client.GetSnapshot(TimeSpan.FromHours(3));

        Assert.Equal([110.0, 117.0], snapshot.History.Select(p => p.MgDl));
    }

    [Theory]
    [InlineData(1)] // sensor not active
    [InlineData(10)] // "???"
    [InlineData(38)]
    public void Error_codes_are_never_shown_as_glucose(double code)
    {
        using var http = new FakeTransport();
        http.On("api/v1/entries/sgv.json", _ => (200, Entries((code, Now, "NOT COMPUTABLE"), (117, Now.AddMinutes(-5), "Flat"))));
        var client = new NightscoutClient(http, Site, null, () => Now);

        var latest = client.GetLatestReading();
        var snapshot = client.GetSnapshot(TimeSpan.FromHours(3));

        Assert.Equal(117, latest!.MgDl);
        Assert.Equal(Now.AddMinutes(-5), latest.Time); // keeps its own time, so it goes stale as usual
        Assert.Equal(117, snapshot.Latest!.MgDl);
        Assert.Equal(Trend.Flat, snapshot.Latest.Trend);
        Assert.Single(snapshot.History);
    }

    [Fact]
    public void The_lowest_real_reading_is_kept()
    {
        using var http = new FakeTransport();
        http.On("api/v1/entries/sgv.json", _ => (200, Entries((39, Now, "SingleDown"))));
        var client = new NightscoutClient(http, Site, null, () => Now);

        Assert.Equal(39, client.GetLatestReading()!.MgDl);
        Assert.Equal(39, client.GetSnapshot(TimeSpan.FromHours(1)).Latest!.MgDl);
    }

    [Fact]
    public void Snapshot_without_a_window_uses_the_small_request()
    {
        using var http = new FakeTransport();
        http.On("api/v1/entries/sgv.json", _ => (200, Entries((117, Now, "Flat"))));
        var client = new NightscoutClient(http, Site, null, () => Now);

        var snapshot = client.GetSnapshot(TimeSpan.Zero);

        Assert.Empty(snapshot.History);
        Assert.Equal("?find[sgv][$gte]=39&count=2", Uri.UnescapeDataString(http.Requests[0].Url.Query));
    }

    private sealed record Request(Uri Url, string? Bearer);

    private sealed class FakeTransport : IHttpTransport
    {
        private readonly List<(string Path, Func<Request, (int Status, string Body)> Respond)> routes = [];

        public List<Request> Requests { get; } = [];

        public void On(string pathContains, Func<Request, (int Status, string Body)> respond) => this.routes.Add((pathContains, respond));

        public HttpResult Fetch(Uri url, string? bearerToken)
        {
            var request = new Request(url, bearerToken);
            this.Requests.Add(request);
            var route = this.routes.FirstOrDefault(r => url.AbsolutePath.Contains(r.Path, StringComparison.Ordinal));
            if (route.Respond is null)
            {
                return new HttpResult(404, []);
            }
            var (status, body) = route.Respond(request);
            return new HttpResult(status, Encoding.UTF8.GetBytes(body));
        }

        public void Dispose()
        {
        }
    }
}
