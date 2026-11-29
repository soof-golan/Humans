using System.Net;
using AwesomeAssertions;
using Humans.Web.Extensions;
using Humans.Web.Tests.Infrastructure;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Xunit;

namespace Humans.Web.Tests.Filters;

/// <summary>The login page offers only the ways in that work, and goes straight to pretix when it is the only one.</summary>
public sealed class LoginPageMethodsTests(NoDatabaseFactory factory) : IClassFixture<NoDatabaseFactory>
{
    private const string Authorize = "https://tickets.example.org/org/oauth2/v1/authorize";

    private HttpClient Client(bool pretix, bool google)
    {
        var app = factory.WithWebHostBuilder(builder =>
        {
            if (!google)
            {
                builder.UseSetting("Authentication:Google:ClientId", "");
                builder.UseSetting("Authentication:Google:ClientSecret", "");
            }

            if (!pretix)
                return;

            builder.UseSetting("Authentication:Pretix:Authority", "https://tickets.example.org/org");
            builder.UseSetting("Authentication:Pretix:ClientId", "client");
            builder.UseSetting("Authentication:Pretix:ClientSecret", "secret");
            // The provider's discovery document, given instead of fetched.
            builder.ConfigureTestServices(services => services.Configure<OpenIdConnectOptions>(
                PretixSignInExtensions.Scheme,
                options => options.Configuration = new OpenIdConnectConfiguration { AuthorizationEndpoint = Authorize }));
        });
        return app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
    }

    [HumansFact]
    public async Task Login_Default_DoesNotOfferMcpScheme()
    {
        var html = await Client(pretix: false, google: true).GetStringAsync("/Account/Login");

        html.Should().NotContain("MCP");
    }

    [HumansFact]
    public async Task Login_NoPretix_ShowsSignInLinkForm()
    {
        var html = await Client(pretix: false, google: true).GetStringAsync("/Account/Login");

        html.Should().Contain("SignInLinkRequest");
    }

    [HumansFact]
    public async Task Login_PretixOnly_RedirectsToPretix()
    {
        var response = await Client(pretix: true, google: false).GetAsync("/Account/Login?ReturnUrl=%2FShifts");

        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        response.Headers.Location!.ToString().Should().StartWith(Authorize);
    }

    [HumansTheory]
    [InlineData("/Account/Login?error=sign-in-failed", "Mozilla/5.0")]
    [InlineData("/Account/Login", "WhatsApp/2.23.20.0")]
    public async Task Login_PretixOnlyFailureOrCrawler_RendersPage(string url, string userAgent)
    {
        var client = Client(pretix: true, google: false);
        client.DefaultRequestHeaders.UserAgent.ParseAdd(userAgent);

        var response = await client.GetAsync(url);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync()).Should().NotContain("SignInLinkRequest");
    }

    [HumansFact]
    public async Task Login_PretixBesideGoogle_RendersPage()
    {
        var response = await Client(pretix: true, google: true).GetAsync("/Account/Login");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }
}
