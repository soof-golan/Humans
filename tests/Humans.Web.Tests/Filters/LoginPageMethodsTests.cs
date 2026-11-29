using System.Text.RegularExpressions;
using AwesomeAssertions;
using Humans.Web.Tests.Infrastructure;
using Xunit;

namespace Humans.Web.Tests.Filters;

/// <summary>The login page offers only the ways in that work.</summary>
public sealed class LoginPageMethodsTests(NoDatabaseFactory factory) : IClassFixture<NoDatabaseFactory>
{
    [HumansFact]
    public async Task Login_Default_DoesNotOfferMcpScheme()
    {
        var html = await factory.CreateClient().GetStringAsync("/Account/Login");

        html.Should().NotContain("MCP");
    }

    [HumansFact]
    public async Task Login_PretixConfigured_HidesSignInLinkForm()
    {
        using var app = factory.WithWebHostBuilder(builder => builder
            .UseSetting("Authentication:Pretix:Authority", "https://tickets.example.org/org")
            .UseSetting("Authentication:Pretix:ClientId", "client")
            .UseSetting("Authentication:Pretix:ClientSecret", "secret"));

        var html = await app.CreateClient().GetStringAsync("/Account/Login");

        SignInLinkFormTag(html).Should().Contain("d-none");
    }

    [HumansFact]
    public async Task Login_NoPretix_ShowsSignInLinkForm()
    {
        var html = await factory.CreateClient().GetStringAsync("/Account/Login");

        SignInLinkFormTag(html).Should().Contain("d-flex");
    }

    private static string SignInLinkFormTag(string html) =>
        Regex.Match(html, "<form[^>]*SignInLinkRequest[^>]*>", RegexOptions.None, TimeSpan.FromSeconds(1)).Value;
}
