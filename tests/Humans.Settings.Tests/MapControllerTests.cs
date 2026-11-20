using AwesomeAssertions;
using Humans.Settings.Contracts;
using Humans.Settings.Controllers;
using Humans.Settings.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Humans.Settings.Tests;

/// <summary>
/// The embedded map's sign-in bounce: once per browser session the tab goes through the map's own server and comes
/// back, because the frame cannot reach the identity provider the two sites share.
/// </summary>
public sealed class MapControllerTests
{
    private const string Map = "https://map.example.org/dashboard";
    private const string SignIn = "https://api.map.example.org/auth/ensure";

    private readonly ExternalLinks _links = new(
        Substitute.For<IServiceScopeFactory>(), NullLogger<ExternalLinks>.Instance);

    private (IActionResult Result, HttpContext Http) Open(string query = "", string? cookie = null)
    {
        var http = new DefaultHttpContext();
        http.Request.Scheme = "https";
        http.Request.Host = new HostString("humans.example.org");
        http.Request.QueryString = new QueryString(query);
        if (cookie is not null)
            http.Request.Headers.Cookie = cookie;

        var controller = new MapController(_links)
        {
            ControllerContext = new ControllerContext { HttpContext = http },
        };
        return (controller.Index(), http);
    }

    [HumansFact]
    public void NoMapSet_IsNotFound()
    {
        _links.Set(SettingKeys.MapSignInUrl, SignIn);

        Open().Result.Should().BeOfType<NotFoundResult>();
    }

    [HumansFact]
    public void WithNoSignInAddress_TheMapOpensAtOnce()
    {
        _links.Set(SettingKeys.MapEmbedUrl, Map);

        var (result, http) = Open();

        result.Should().BeOfType<ViewResult>().Which.Model.Should().Be(Map);
        http.Response.Headers.SetCookie.Should().BeEmpty();
    }

    [HumansFact]
    public void TheFirstVisit_GoesThroughTheMapsSignIn_NamingThisPageToComeBackTo()
    {
        _links.Set(SettingKeys.MapEmbedUrl, Map);
        _links.Set(SettingKeys.MapSignInUrl, SignIn);

        var (result, http) = Open();

        result.Should().BeOfType<RedirectResult>().Which.Url.Should().Be(
            SignIn + "?return_to=https%3A%2F%2Fhumans.example.org%2FMap%3Fsso%3D1");
        // Set before leaving: whatever comes back, this browser is not sent round again.
        var cookie = http.Response.Headers.SetCookie.ToString();
        cookie.Should().StartWith(MapController.SignInTriedCookie + "=1");
        cookie.Should().Contain("httponly").And.Contain("secure").And.Contain("samesite=lax");
        cookie.Should().NotContain("expires", "a session cookie: the next browser session tries once more");
    }

    [HumansTheory]
    [Xunit.InlineData("?sso=1", null)]
    [Xunit.InlineData("", "map-sso=1")]
    [Xunit.InlineData("?error=cancelled", "map-sso=1")]
    public void ComingBack_OrHavingTriedThisSession_OpensTheMapWithoutAnotherBounce(string query, string? cookie)
    {
        _links.Set(SettingKeys.MapEmbedUrl, Map);
        _links.Set(SettingKeys.MapSignInUrl, SignIn);

        Open(query, cookie).Result.Should().BeOfType<ViewResult>().Which.Model.Should().Be(Map);
    }

    [HumansFact]
    public void ASignInAddressThatAlreadyHasAQuery_GetsTheReturnAddressAppended()
    {
        _links.Set(SettingKeys.MapEmbedUrl, Map);
        _links.Set(SettingKeys.MapSignInUrl, SignIn + "?site=kb");

        Open().Result.Should().BeOfType<RedirectResult>().Which.Url.Should().StartWith(SignIn + "?site=kb&return_to=https%3A");
    }
}
