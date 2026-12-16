using GlucoseGlance.Nightscout;

namespace GlucoseGlance.Tests;

public class NightscoutUrlTests
{
    [Theory]
    [InlineData("https://my.site.example", "https://my.site.example/")]
    [InlineData("  https://my.site.example/  ", "https://my.site.example/")]
    [InlineData("my.site.example", "https://my.site.example/")]
    [InlineData("https://my.site.example/nightscout//", "https://my.site.example/nightscout/")]
    [InlineData("https://my.site.example:8443", "https://my.site.example:8443/")]
    [InlineData("http://localhost:1337", "http://localhost:1337/")]
    [InlineData("http://127.0.0.1:1337/ns", "http://127.0.0.1:1337/ns/")]
    public void Accepts_and_normalises_valid_addresses(string input, string expected)
    {
        Assert.True(NightscoutUrl.TryParse(input, out var uri, out var error));
        Assert.Null(error);
        Assert.Equal(expected, uri.AbsoluteUri);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    [InlineData("http://my.site.example")] // plain http to another machine
    [InlineData("ftp://my.site.example")]
    [InlineData("https://user:secret@my.site.example")] // credentials in the URL
    [InlineData("https://my.site.example/?token=abc")] // token in the URL
    [InlineData("https://my.site.example/#frag")]
    [InlineData("https://")]
    public void Rejects_unsafe_or_invalid_addresses(string? input)
    {
        Assert.False(NightscoutUrl.TryParse(input, out var uri, out var error));
        Assert.Null(uri);
        Assert.False(string.IsNullOrWhiteSpace(error));
    }
}
