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

    private readonly ISettingsService _settings = Substitute.For<ISettingsService>();

    /// <summary>The active event, carrying the given addresses.</summary>
    private void ActiveEvent(string? map, string? signIn = null) =>
        _settings.GetActiveEventSettings().Returns(new EventSettingsInfo(
            Guid.NewGuid(), "Kiez Burn 2027", 2027, "Europe/Berlin", new NodaTime.LocalDate(2027, 6, 22), -5, 6, 8,
            new Dictionary<int, int>(), null, null, MapEmbedUrl: map, MapSignInUrl: signIn));

    private (IActionResult Result, HttpContext Http) Open(string query = "", string? cookie = null)
    {
        var services = new ServiceCollection();
        services.AddScoped(_ => _settings);
        var activeEvent = new SectionSwitches(
            services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(),
            new ExternalLinks(Substitute.For<IServiceScopeFactory>(), NullLogger<ExternalLinks>.Instance), [],
            NullLogger<SectionSwitches>.Instance);

        var http = new DefaultHttpContext();
        http.Request.Scheme = "https";
        http.Request.Host = new HostString("humans.example.org");
        http.Request.QueryString = new QueryString(query);
        if (cookie is not null)
            http.Request.Headers.Cookie = cookie;

        var controller = new MapController(activeEvent)
        {
            ControllerContext = new ControllerContext { HttpContext = http },
        };
        return (controller.Index(), http);
    }

    [HumansFact]
    public void NoMapSet_IsNotFound()
    {
        ActiveEvent(map: null, SignIn);

        Open().Result.Should().BeOfType<NotFoundResult>();
    }

    [HumansFact]
    public void NoActiveEvent_IsNotFound()
    {
        _settings.GetActiveEventSettings().Returns((EventSettingsInfo?)null);

        Open().Result.Should().BeOfType<NotFoundResult>();
    }

    [HumansFact]
    public void WithNoSignInAddress_TheMapOpensAtOnce()
    {
        ActiveEvent(Map);

        var (result, http) = Open();

        result.Should().BeOfType<ViewResult>().Which.Model.Should().Be(Map);
        http.Response.Headers.SetCookie.Should().BeEmpty();
    }

    [HumansFact]
    public void FirstVisit_RedirectsThroughMapSignIn_WithReturnAddress()
    {
        ActiveEvent(Map, SignIn);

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
    public void TriedThisSession_OpensMapWithoutBounce(string query, string? cookie)
    {
        ActiveEvent(Map, SignIn);

        Open(query, cookie).Result.Should().BeOfType<ViewResult>().Which.Model.Should().Be(Map);
    }

    [HumansFact]
    public void SignInAddressWithQuery_GetsReturnAddressAppended()
    {
        ActiveEvent(Map, SignIn + "?site=kb");

        Open().Result.Should().BeOfType<RedirectResult>().Which.Url.Should().StartWith(SignIn + "?site=kb&return_to=https%3A");
    }
}
