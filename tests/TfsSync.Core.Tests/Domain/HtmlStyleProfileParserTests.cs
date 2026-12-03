using TfsSync.Core.Domain;

namespace TfsSync.Core.Tests.Domain;

public sealed class HtmlStyleProfileParserTests
{
    [Theory]
    [InlineData("plain", HtmlStyleProfile.Plain)]
    [InlineData("PLAIN", HtmlStyleProfile.Plain)]
    [InlineData("default", HtmlStyleProfile.Default)]
    [InlineData("Inline-Styled", HtmlStyleProfile.InlineStyled)]
    [InlineData("inlinestyled", HtmlStyleProfile.InlineStyled)]
    public void TryParse_KnownName_ReturnsProfile(string value, HtmlStyleProfile expected)
    {
        bool parsed = HtmlStyleProfileParser.TryParse(value, out HtmlStyleProfile profile);

        parsed.ShouldBeTrue();
        profile.ShouldBe(expected);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void TryParse_BlankInput_DefaultsToDefault(string? value)
    {
        bool parsed = HtmlStyleProfileParser.TryParse(value, out HtmlStyleProfile profile);

        parsed.ShouldBeTrue();
        profile.ShouldBe(HtmlStyleProfile.Default);
    }

    [Theory]
    [InlineData("fancy")]
    [InlineData("inline styled")]
    public void TryParse_UnknownName_ReturnsFalse(string value)
    {
        bool parsed = HtmlStyleProfileParser.TryParse(value, out _);

        parsed.ShouldBeFalse();
    }

    [Fact]
    public void ParseOrDefault_UnknownName_ReturnsDefault()
    {
        HtmlStyleProfileParser.ParseOrDefault("fancy").ShouldBe(HtmlStyleProfile.Default);
    }

    [Fact]
    public void ParseOrDefault_KnownName_ReturnsProfile()
    {
        HtmlStyleProfileParser.ParseOrDefault("plain").ShouldBe(HtmlStyleProfile.Plain);
    }
}
