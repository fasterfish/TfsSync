using TfsSync.Cli.Services;
using TfsSync.Core.Application.Api;

namespace TfsSync.Cli.Tests;

public sealed class TfsConnectionResolverTests
{
    [Fact]
    public void ResolveProject_FlagWinsOverEnvironment()
    {
        Func<string, string?> environment = CreateEnvironment((TfsConnectionResolver.ProjectVariable, "FromEnv"));

        string? project = TfsConnectionResolver.ResolveProject("FromFlag", environment);

        project.ShouldBe("FromFlag");
    }

    [Fact]
    public void ResolveProject_FallsBackToEnvironment()
    {
        Func<string, string?> environment = CreateEnvironment((TfsConnectionResolver.ProjectVariable, "FromEnv"));

        string? project = TfsConnectionResolver.ResolveProject(null, environment);

        project.ShouldBe("FromEnv");
    }

    [Fact]
    public void Resolve_WithFlagUrlAndPatEnvironment_UsesPatAuthentication()
    {
        Func<string, string?> environment = CreateEnvironment((TfsConnectionResolver.PatVariable, "token"));

        TfsConnectionResolution result = TfsConnectionResolver.Resolve(
            "https://dev.azure.com/org",
            auth: null,
            apiVersion: null,
            environment);

        result.Error.ShouldBeNull();
        result.Options.ShouldNotBeNull();
        result.Options.BaseUrl.AbsoluteUri.ShouldBe("https://dev.azure.com/org/");
        result.Options.AuthMode.ShouldBe(TfsAuthMode.Pat);
        result.Options.ApiVersion.ShouldBe("6.0");
    }

    [Fact]
    public void Resolve_FlagUrlWinsOverEnvironmentUrl()
    {
        Func<string, string?> environment = CreateEnvironment(
            (TfsConnectionResolver.UrlVariable, "https://tfs.local/tfs/DefaultCollection/"));

        TfsConnectionResolution result = TfsConnectionResolver.Resolve(
            "https://dev.azure.com/org/",
            auth: "none",
            apiVersion: null,
            environment);

        result.Options.ShouldNotBeNull();
        result.Options.BaseUrl.AbsoluteUri.ShouldBe("https://dev.azure.com/org/");
    }

    [Fact]
    public void Resolve_ApiVersionPrecedence_IsFlagThenEnvironmentThenDefault()
    {
        Func<string, string?> environment = CreateEnvironment((TfsConnectionResolver.ApiVersionVariable, "7.1"));

        TfsConnectionResolver.Resolve("https://dev.azure.com/org/", "none", "7.2", environment)
            .Options!.ApiVersion.ShouldBe("7.2");
        TfsConnectionResolver.Resolve("https://dev.azure.com/org/", "none", null, environment)
            .Options!.ApiVersion.ShouldBe("7.1");
        TfsConnectionResolver.Resolve("https://dev.azure.com/org/", "none", null, CreateEnvironment())
            .Options!.ApiVersion.ShouldBe("6.0");
    }

    [Fact]
    public void Resolve_MissingUrl_ReturnsConfigurationError()
    {
        TfsConnectionResolution result = TfsConnectionResolver.Resolve(
            url: null,
            auth: null,
            apiVersion: null,
            CreateEnvironment());

        result.Options.ShouldBeNull();
        result.Error.ShouldNotBeNull();
        result.Error.ShouldContain(TfsConnectionResolver.UrlVariable);
    }

    [Fact]
    public void Resolve_NonHttpUrl_ReturnsConfigurationError()
    {
        TfsConnectionResolution result = TfsConnectionResolver.Resolve(
            "ftp://tfs.local/",
            auth: null,
            apiVersion: null,
            CreateEnvironment());

        result.Options.ShouldBeNull();
        result.Error.ShouldNotBeNull();
    }

    [Fact]
    public void Resolve_CloudUrlWithProjectName_ReturnsConfigurationError()
    {
        TfsConnectionResolution result = TfsConnectionResolver.Resolve(
            "https://dev.azure.com/org/project",
            auth: "none",
            apiVersion: null,
            CreateEnvironment());

        result.Options.ShouldBeNull();
        result.Error.ShouldNotBeNull();
        result.Error.ShouldContain("organization URL");
        result.Error.ShouldContain("https://dev.azure.com/{org}/");
        result.Error.ShouldContain("without the project name");
        result.Error.ShouldContain("--project");
    }

    [Fact]
    public void Resolve_CloudUrlWithProjectNameFromEnvironment_ReturnsConfigurationError()
    {
        Func<string, string?> environment = CreateEnvironment(
            (TfsConnectionResolver.UrlVariable, "https://dev.azure.com/org/project/"));

        TfsConnectionResolution result = TfsConnectionResolver.Resolve(
            url: null,
            auth: "none",
            apiVersion: null,
            environment);

        result.Options.ShouldBeNull();
        result.Error.ShouldNotBeNull();
        result.Error.ShouldContain(TfsConnectionResolver.UrlVariable);
    }

    [Fact]
    public void Resolve_OnPremCollectionUrlWithPathSegments_Succeeds()
    {
        TfsConnectionResolution result = TfsConnectionResolver.Resolve(
            "https://tfs.local/tfs/DefaultCollection/",
            auth: "none",
            apiVersion: null,
            CreateEnvironment());

        result.Error.ShouldBeNull();
        result.Options.ShouldNotBeNull();
        result.Options.BaseUrl.AbsoluteUri.ShouldBe("https://tfs.local/tfs/DefaultCollection/");
    }

    [Fact]
    public void Resolve_UnknownAuthMode_ReturnsConfigurationError()
    {
        TfsConnectionResolution result = TfsConnectionResolver.Resolve(
            "https://dev.azure.com/org/",
            auth: "oauth",
            apiVersion: null,
            CreateEnvironment());

        result.Options.ShouldBeNull();
        result.Error.ShouldNotBeNull();
        result.Error.ShouldContain("oauth");
    }

    [Fact]
    public void Resolve_PatModeWithoutToken_ReturnsConfigurationError()
    {
        TfsConnectionResolution result = TfsConnectionResolver.Resolve(
            "https://dev.azure.com/org/",
            auth: "pat",
            apiVersion: null,
            CreateEnvironment());

        result.Options.ShouldBeNull();
        result.Error.ShouldNotBeNull();
        result.Error.ShouldContain(TfsConnectionResolver.PatVariable);
    }

    [Fact]
    public void Resolve_NtlmMode_DoesNotRequireToken()
    {
        TfsConnectionResolution result = TfsConnectionResolver.Resolve(
            "https://tfs.local/tfs/DefaultCollection",
            auth: "ntlm",
            apiVersion: null,
            CreateEnvironment());

        result.Error.ShouldBeNull();
        result.Options.ShouldNotBeNull();
        result.Options.AuthMode.ShouldBe(TfsAuthMode.Ntlm);
        result.Options.UseDefaultCredentials.ShouldBeTrue();
    }

    [Fact]
    public void Resolve_WorkItemTemplate_FillMissingFlagsAndEnvironment()
    {
        TfsConnectionResolution result = TfsConnectionResolver.Resolve(
            url: null,
            auth: null,
            apiVersion: null,
            CreateEnvironment(),
            defaultUrl: "https://tfs.local/tfs/DefaultCollection/",
            defaultAuth: "ntlm",
            defaultApiVersion: "5.1");

        result.Error.ShouldBeNull();
        result.Options.ShouldNotBeNull();
        result.Options.BaseUrl.AbsoluteUri.ShouldBe("https://tfs.local/tfs/DefaultCollection/");
        result.Options.AuthMode.ShouldBe(TfsAuthMode.Ntlm);
        result.Options.ApiVersion.ShouldBe("5.1");
    }

    [Fact]
    public void Resolve_FlagsWinOverWorkItemTemplate()
    {
        TfsConnectionResolution result = TfsConnectionResolver.Resolve(
            "https://dev.azure.com/org/",
            "none",
            "7.2",
            CreateEnvironment((TfsConnectionResolver.PatVariable, "token")),
            defaultUrl: "https://tfs.local/tfs/DefaultCollection/",
            defaultAuth: "ntlm",
            defaultApiVersion: "5.1");

        result.Options.ShouldNotBeNull();
        result.Options.BaseUrl.AbsoluteUri.ShouldBe("https://dev.azure.com/org/");
        result.Options.AuthMode.ShouldBe(TfsAuthMode.None);
        result.Options.ApiVersion.ShouldBe("7.2");
    }

    [Fact]
    public void Resolve_EnvironmentWinsOverWorkItemTemplate()
    {
        Func<string, string?> environment = CreateEnvironment(
            (TfsConnectionResolver.UrlVariable, "https://env.local/tfs/DefaultCollection/"),
            (TfsConnectionResolver.AuthVariable, "pat"),
            (TfsConnectionResolver.PatVariable, "token"),
            (TfsConnectionResolver.ApiVersionVariable, "7.1"));

        TfsConnectionResolution result = TfsConnectionResolver.Resolve(
            url: null,
            auth: null,
            apiVersion: null,
            environment,
            defaultUrl: "https://tfs.local/tfs/DefaultCollection/",
            defaultAuth: "ntlm",
            defaultApiVersion: "5.1");

        result.Options.ShouldNotBeNull();
        result.Options.BaseUrl.AbsoluteUri.ShouldBe("https://env.local/tfs/DefaultCollection/");
        result.Options.AuthMode.ShouldBe(TfsAuthMode.Pat);
        result.Options.ApiVersion.ShouldBe("7.1");
    }

    [Fact]
    public void Resolve_ManifestDefaultPatWithoutToken_ReturnsConfigurationError()
    {
        TfsConnectionResolution result = TfsConnectionResolver.Resolve(
            url: null,
            auth: null,
            apiVersion: null,
            CreateEnvironment(),
            defaultUrl: "https://dev.azure.com/org/",
            defaultAuth: "pat");

        result.Options.ShouldBeNull();
        result.Error.ShouldNotBeNull();
        result.Error.ShouldContain(TfsConnectionResolver.PatVariable);
    }

    [Theory]
    [InlineData("https://tfs.local/tfs/DefaultCollection/?api-version=6.0")]
    [InlineData("https://tfs.local/tfs/DefaultCollection/#fragment")]
    [InlineData("https://user:secret@tfs.local/tfs/DefaultCollection/")]
    public void Resolve_UrlWithQueryFragmentOrUserInfo_ReturnsConfigurationError(string candidate)
    {
        TfsConnectionResolution result = TfsConnectionResolver.Resolve(
            candidate,
            auth: "none",
            apiVersion: null,
            CreateEnvironment());

        result.Options.ShouldBeNull();
        result.Error.ShouldNotBeNull();
        result.Error.ShouldContain("query string");
        result.Error.ShouldNotContain("secret");
    }

    [Fact]
    public void IsUrlConfigured_ChecksFlagEnvironmentAndWorkItemTemplate()
    {
        Func<string, string?> empty = CreateEnvironment();
        TfsConnectionResolver.IsUrlConfigured(null, empty).ShouldBeFalse();
        TfsConnectionResolver.IsUrlConfigured("https://dev.azure.com/org/", empty).ShouldBeTrue();
        TfsConnectionResolver.IsUrlConfigured(
                null,
                CreateEnvironment((TfsConnectionResolver.UrlVariable, "https://dev.azure.com/org/")),
                null)
            .ShouldBeTrue();
        TfsConnectionResolver.IsUrlConfigured(null, empty, "https://tfs.local/tfs/DefaultCollection/")
            .ShouldBeTrue();
        TfsConnectionResolver.IsUrlConfigured("  ", empty, "  ").ShouldBeFalse();
    }

    private static Func<string, string?> CreateEnvironment(params (string Name, string Value)[] values)
    {
        Dictionary<string, string?> environment = values.ToDictionary(
            static entry => entry.Name,
            static entry => (string?)entry.Value,
            StringComparer.Ordinal);

        return name => environment.TryGetValue(name, out string? value) ? value : null;
    }
}
