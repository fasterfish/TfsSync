using TfsSync.Core.Application.Api;

namespace TfsSync.Core.Tests.Application;

public sealed class TfsClientOptionsTests
{
    public static TheoryData<Uri> BaseUrls => new()
    {
        new Uri("https://tfs.local/tfs/DefaultCollection"),
        new Uri("https://tfs.local/tfs/DefaultCollection/"),
        new Uri("https://dev.azure.com/my-org"),
        new Uri("https://dev.azure.com/my-org/"),
    };

    [Theory]
    [MemberData(nameof(BaseUrls))]
    public void BaseUrl_IsNormalizedToTrailingSlash(Uri baseUrl)
    {
        TfsClientOptions options = new TfsClientOptions { BaseUrl = baseUrl };

        options.BaseUrl.AbsoluteUri.ShouldEndWith("/");
        options.BaseUrl.IsAbsoluteUri.ShouldBeTrue();
    }

    [Theory]
    [InlineData(TfsAuthMode.None, false)]
    [InlineData(TfsAuthMode.Pat, false)]
    [InlineData(TfsAuthMode.Ntlm, true)]
    public void UseDefaultCredentials_ReflectsAuthMode(TfsAuthMode authMode, bool expected)
    {
        TfsClientOptions options = new TfsClientOptions { BaseUrl = new Uri("https://tfs.local/"), AuthMode = authMode };

        options.UseDefaultCredentials.ShouldBe(expected);
    }

    [Fact]
    public void Defaults_UseApiVersionSixAndBoundedRetries()
    {
        TfsClientOptions options = new TfsClientOptions { BaseUrl = new Uri("https://tfs.local/") };

        options.ApiVersion.ShouldBe("6.0");
        options.MaxRetries.ShouldBe(3);
        options.Timeout.ShouldBe(TimeSpan.FromSeconds(100));
        options.RetryBaseDelay.ShouldBe(TimeSpan.FromSeconds(1));
        options.AuthMode.ShouldBe(TfsAuthMode.None);
    }

    [Fact]
    public void BaseUrl_WithNullValue_ThrowsArgumentNullException()
    {
        Should.Throw<ArgumentNullException>(() => new TfsClientOptions { BaseUrl = null! });
    }
}
