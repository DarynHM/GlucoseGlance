using GlucoseGlance.Settings;

namespace GlucoseGlance.Tests;

public class FontRulesTests
{
    [Theory]
    [InlineData(@"C:\Fonts\MyFont.ttf")]
    [InlineData(@"D:\some folder\Font Bold.OTF")]
    [InlineData(@"C:\Users\me\AppData\Local\Microsoft\Windows\Fonts\collection.ttc")]
    [InlineData("C:/Fonts/forward-slashes.ttf")]
    public void Accepts_local_font_files(string path)
    {
        Assert.True(FontRules.IsAllowedFile(path, out var error));
        Assert.Null(error);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(@"\\server\share\font.ttf")] // would send Windows credentials to the server
    [InlineData("//server/share/font.ttf")]
    [InlineData(@"\\?\C:\Fonts\font.ttf")] // device path
    [InlineData(@"\\.\pipe\font.ttf")]
    [InlineData(@"\/server\share\font.ttf")]
    [InlineData(@"Fonts\font.ttf")] // relative
    [InlineData(@"C:font.ttf")] // drive-relative
    [InlineData(@"\Fonts\font.ttf")] // root of the current drive
    [InlineData(@"C:\Fonts\font.exe")]
    [InlineData(@"C:\Fonts\font.fon")]
    [InlineData(@"C:\Fonts\font.ttf.lnk")]
    [InlineData("C:\\Fonts\\font\n.ttf")]
    public void Rejects_unsafe_or_unsupported_paths(string? path)
    {
        Assert.False(FontRules.IsAllowedFile(path, out var error));
        Assert.False(string.IsNullOrWhiteSpace(error));
    }

    [Fact]
    public void Rejects_very_long_paths() =>
        Assert.False(FontRules.IsAllowedFile(@"C:\" + new string('a', 1100) + ".ttf", out _));

    [Theory]
    [InlineData("", true)]
    [InlineData("Consolas", true)]
    [InlineData("Cascadia Mono SemiBold", true)]
    [InlineData("A name that is much longer than Windows allows", false)]
    [InlineData(" Consolas", false)]
    [InlineData("Bad\u0001Name", false)]
    public void Checks_font_names(string name, bool valid) =>
        Assert.Equal(valid, FontRules.IsValidName(name));

    [Fact]
    public void Settings_drop_invalid_font_choices()
    {
        var settings = new AppSettings
        {
            FontName = "  Consolas  ",
            FontFile = @"\\server\share\evil.ttf",
        }.Normalize();
        Assert.Equal("Consolas", settings.FontName);
        Assert.Equal("", settings.FontFile);

        settings.FontName = new string('x', 40);
        settings.FontFile = @" C:\Fonts\ok.ttf ";
        settings.Normalize();
        Assert.Equal("", settings.FontName);
        Assert.Equal(@"C:\Fonts\ok.ttf", settings.FontFile);
    }
}
