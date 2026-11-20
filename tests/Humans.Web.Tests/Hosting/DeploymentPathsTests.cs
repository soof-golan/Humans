using System.Net;
using AwesomeAssertions;
using Humans.Base.Hosting;
using Humans.Base.Interfaces;
using Humans.Base.Localization;
using Humans.Web.Hosting;
using Humans.Web.Localization;
using Humans.Web.Tests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace Humans.Web.Tests.Hosting;

/// <summary>
/// The address map is laid over the routes, not added to them: a deployment segment is rewritten on the way in and
/// written on the way out, and the canonical address never stops working.
/// </summary>
public sealed class DeploymentPathsTests(NoDatabaseFactory factory) : IClassFixture<NoDatabaseFactory>
{
    private static readonly IReadOnlySet<string> Routes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "Barrios", "Camps", "Events", "Shifts", "Teams", "Settings", "Account", "Home", "api", "health",
    };

    private static readonly IReadOnlySet<string> StaticRoots =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "css", "js", "img", "favicon.ico" };

    private static Dictionary<string, string> Map(params (string From, string To)[] entries) =>
        entries.ToDictionary(e => e.From, e => e.To, StringComparer.OrdinalIgnoreCase);

    private static readonly Dictionary<string, string> Kiezburn =
        Map(("Barrios", "Kieze"), ("Camps", "Kieze"), ("Events", "Workshops"), ("Shifts", "Co-create"));

    private static (DeploymentPaths Paths, Terminology Terminology) Build(Dictionary<string, string> map)
    {
        var terminology = new Terminology(TerminologyWords.Empty.WithPaths(map));
        var endpoints = new DefaultEndpointDataSource(new[]
            {
                "Barrios/{slug?}", "Camps/{slug?}", "Events/{action}", "Shifts", "Teams", "Settings", "Account/Login",
                "api/version", "health",
            }
            .Select(template => (Endpoint)new RouteEndpoint(
                _ => Task.CompletedTask, RoutePatternFactory.Parse(template), 0, EndpointMetadataCollection.Empty, template))
            .Append(new RouteEndpoint(
                _ => Task.CompletedTask,
                RoutePatternFactory.Parse(
                    "{controller=Home}/{action=Index}/{id?}", defaults: null, parameterPolicies: null,
                    requiredValues: new { controller = "Home", action = "Index" }),
                0, EndpointMetadataCollection.Empty, "conventional")));
        var environment = Substitute.For<IWebHostEnvironment>();
        environment.WebRootFileProvider.Returns(new NullFileProvider());
        return (new DeploymentPaths(terminology, endpoints, environment, NullLogger<DeploymentPaths>.Instance), terminology);
    }

    [HumansFact]
    public void TheShippedKiezburnMapKeepsEveryRule()
    {
        PathRules.Problems(Kiezburn, Routes, StaticRoots).Should().BeEmpty();
        var shipped = Terminology.Load(
            Path.Combine(Architecture.Ratchet.RatchetTestRunner.LocateRepoRoot(), "src", "Humans.Web", "Terminology"), "kiezburn");
        shipped.Words.Paths.Should().BeEquivalentTo(Kiezburn);
    }

    [HumansTheory]
    [InlineData("Settings", "Einstellungen", "cannot be renamed")]
    [InlineData("Account", "Konto", "cannot be renamed")]
    [InlineData("api", "schnittstelle", "cannot be renamed")]
    [InlineData("css", "styles", "cannot be renamed")]
    [InlineData("Nowhere", "Somewhere", "not where any page lives")]
    [InlineData("Shifts", "co create", "letters, digits or hyphens")]
    [InlineData("Shifts", "a/b", "letters, digits or hyphens")]
    [InlineData("Shifts", "../Settings", "letters, digits or hyphens")]
    [InlineData("Shifts", "", "letters, digits or hyphens")]
    [InlineData("Shifts", "Settings", "is reserved")]
    [InlineData("Shifts", "account", "is reserved")]
    [InlineData("Shifts", "API", "is reserved")]
    [InlineData("Shifts", "js", "is reserved")]
    [InlineData("Shifts", "signin-google", "is reserved")]
    [InlineData("Shifts", "Teams", "already the address of other pages")]
    [InlineData("Shifts", "Workshops", "cannot stand for both")]
    public void AMappingThatWouldBreakNavigationIsRefused(string canonical, string target, string reason)
    {
        var map = new Dictionary<string, string>(Kiezburn, StringComparer.OrdinalIgnoreCase) { [canonical] = target };

        PathRules.Problems(map, Routes, StaticRoots).Should().ContainKey(canonical).WhoseValue.Should().Contain(reason);
    }

    [HumansFact]
    public void ABadStoredEntryIsLeftOut_SoItCannotLockAnyoneOutOfSettings()
    {
        var (paths, _) = Build(Map(("Settings", "Gone"), ("Account", "Gone2"), ("Shifts", "Settings"), ("Events", "Workshops")));

        paths.ToDeployment("/Settings").Should().Be("/Settings");
        paths.ToDeployment("/Account/Login").Should().Be("/Account/Login");
        paths.ToDeployment("/Shifts").Should().Be("/Shifts");
        paths.TryToCanonical("/Settings", out _).Should().BeFalse();
        paths.TryToCanonical("/Gone", out _).Should().BeFalse();
        paths.ToDeployment("/Events/Browse").Should().Be("/Workshops/Browse", "the valid entry still applies");
        paths.Problems(Map(("Settings", "Gone"))).Should().ContainSingle().Which.Should().Contain("cannot be renamed");
    }

    [HumansTheory]
    [InlineData("/Shifts", "/Co-create")]
    [InlineData("/shifts/Mine?week=2#top", "/Co-create/Mine?week=2#top")]
    [InlineData("/Barrios/the-camp/Edit", "/Kieze/the-camp/Edit")]
    [InlineData("/Camps", "/Kieze")]
    [InlineData("/Events?day=1", "/Workshops?day=1")]
    public void OutboundTheFirstSegmentBecomesTheDeployments(string url, string expected)
    {
        var (paths, _) = Build(Kiezburn);

        paths.ToDeployment(url).Should().Be(expected);
        paths.ToDeployment("/humans" + url, "/humans").Should().Be("/humans" + expected);
    }

    [HumansTheory]
    [InlineData("/")]
    [InlineData("/Teams/Shifts")]
    [InlineData("/ShiftsAdmin")]
    [InlineData("/api/Shifts")]
    [InlineData("/css/Shifts.css")]
    [InlineData("/_content/Humans.Shifts/js/shifts.js")]
    [InlineData("//example.org/Shifts")]
    [InlineData("https://example.org/Shifts")]
    [InlineData("Shifts")]
    [InlineData("/Kieze/the-camp")]
    public void OutboundAnythingElseIsLeftAlone(string url)
    {
        var (paths, _) = Build(Kiezburn);

        paths.ToDeployment(url).Should().BeSameAs(url);
    }

    [HumansFact]
    public void TheMapFollowsTheTerminology_AndCostsNothingWhileEmpty()
    {
        var (paths, terminology) = Build([]);
        paths.IsEmpty.Should().BeTrue();
        paths.ToDeployment("/Shifts").Should().Be("/Shifts");

        terminology.SetEdits(TerminologyWords.Parse("""{ "paths": { "Shifts": "Co-create" } }"""));
        paths.IsEmpty.Should().BeFalse();
        paths.ToDeployment("/Shifts").Should().Be("/Co-create");

        terminology.SetEdits(TerminologyWords.Empty);
        paths.IsEmpty.Should().BeTrue();
        paths.TryToCanonical("/Co-create", out _).Should().BeFalse();
    }

    private static async Task<(DefaultHttpContext Context, bool Served)> RequestAsync(
        string method, string path, string query = "", Dictionary<string, string>? map = null)
    {
        var served = false;
        var context = new DefaultHttpContext();
        context.Request.Method = method;
        context.Request.PathBase = "/humans";
        context.Request.Path = path;
        context.Request.QueryString = new QueryString(query);
        await new DeploymentPathMiddleware(_ => { served = true; return Task.CompletedTask; }, Build(map ?? Kiezburn).Paths)
            .InvokeAsync(context);
        return (context, served);
    }

    [HumansTheory]
    [InlineData("GET", "/Kieze/the-camp/Edit", "/Barrios/the-camp/Edit")]
    [InlineData("GET", "/kieze", "/Barrios")]
    [InlineData("POST", "/CO-CREATE/SignUp", "/Shifts/SignUp")]
    [InlineData("GET", "/Workshops", "/Events")]
    public async Task InboundADeploymentSegmentIsRewrittenToTheCanonicalOne(string method, string path, string routed)
    {
        var (context, served) = await RequestAsync(method, path, "?a=1&b=2");

        served.Should().BeTrue();
        context.Request.Path.Value.Should().Be(routed);
        context.Request.PathBase.Value.Should().Be("/humans");
        context.Request.QueryString.Value.Should().Be("?a=1&b=2");
        context.Response.StatusCode.Should().Be(200);
    }

    [HumansTheory]
    [InlineData("GET", "/Teams")]
    [InlineData("GET", "/Teams/Kieze")]
    [InlineData("GET", "/api/Kieze")]
    [InlineData("GET", "/css/site.css")]
    [InlineData("GET", "/")]
    [InlineData("POST", "/Shifts/SignUp")]
    [InlineData("PUT", "/Barrios/the-camp")]
    public async Task InboundEverythingElseIsServedAsItCame(string method, string path)
    {
        var (context, served) = await RequestAsync(method, path);

        served.Should().BeTrue();
        context.Request.Path.Value.Should().Be(path);
    }

    [HumansFact]
    public async Task AGetForTheCanonicalAddressIsSentToTheDeploymentsOne_TemporarilyAndWithItsQuery()
    {
        var (context, served) = await RequestAsync("GET", "/Barrios/the-camp", "?tab=1");

        served.Should().BeFalse();
        context.Response.StatusCode.Should().Be(StatusCodes.Status302Found);
        context.Response.Headers.Location.ToString().Should().Be("/humans/Kieze/the-camp?tab=1");
        (await RequestAsync("HEAD", "/Shifts")).Served.Should().BeFalse();
        (await RequestAsync("GET", "/Shifts", map: [])).Served.Should().BeTrue("with no map nothing is redirected");
    }

    [HumansFact]
    public void TheLinkGeneratorWritesTheDeploymentsSegment_ForPathsAndForFullAddresses()
    {
        var inner = new FixedLinkGenerator("/humans/Shifts/Mine?week=2");
        var generator = new DeploymentPathLinkGenerator(inner, Build(Kiezburn).Paths);
        var context = new DefaultHttpContext();
        context.Request.PathBase = "/humans";

        var none = new RouteValueDictionary();

        generator.GetPathByAddress(context, "x", none).Should().Be("/humans/Co-create/Mine?week=2");
        generator.GetPathByAddress("x", none, pathBase: "/humans").Should().Be("/humans/Co-create/Mine?week=2");
        generator.GetUriByAddress(context, "x", none).Should().Be("https://example.org/humans/Co-create/Mine?week=2");
        generator.GetUriByAddress("x", none, "https", new HostString("example.org"), "/humans")
            .Should().Be("https://example.org/humans/Co-create/Mine?week=2");
        new DeploymentPathLinkGenerator(inner, Build([]).Paths).GetPathByAddress(context, "x", none)
            .Should().BeSameAs(inner.Path);
    }

    private const string Rules = """{ "paths": { "Legal": "Regeln" } }""";

    private WebApplicationFactory<Program> App(params string[] switchedOff)
    {
        var switches = Substitute.For<ISectionSwitches>();
        switches.GetSwitchedOffAsync(Arg.Any<CancellationToken>())
            .Returns(new HashSet<string>(switchedOff, StringComparer.OrdinalIgnoreCase));
        var app = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.RemoveAll<ISectionSwitches>().AddSingleton(switches)));
        app.Services.GetRequiredService<ITerminologyEdits>().SetEdits(TerminologyWords.Parse(Rules));
        return app;
    }

    [HumansFact]
    public async Task ThroughTheRealPipeline_APageIsReachableAtBothAddresses_AndLinksCarryTheDeploymentsOne()
    {
        using var app = App();
        using var client = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        using var deployment = await client.GetAsync("/Regeln", TestContext.Current.CancellationToken);
        using var canonical = await client.GetAsync("/Legal?x=1", TestContext.Current.CancellationToken);
        var login = await client.GetStringAsync("/Account/Login", TestContext.Current.CancellationToken);

        deployment.StatusCode.Should().Be(HttpStatusCode.OK);
        canonical.StatusCode.Should().Be(HttpStatusCode.Redirect);
        canonical.Headers.Location!.ToString().Should().Be("/Regeln?x=1");
        login.Should().Contain("href=\"/Regeln\"").And.NotContain("href=\"/Legal\"");

        using var following = app.CreateClient();
        using var followed = await following.GetAsync("/legal", TestContext.Current.CancellationToken);
        followed.StatusCode.Should().Be(HttpStatusCode.OK);
        followed.RequestMessage!.RequestUri!.AbsolutePath.Should().Be("/Regeln");
    }

    [HumansFact]
    public async Task ThroughTheRealPipeline_UrlActionWritesTheDeploymentsSegment_AndTheSectionIsStillKnown()
    {
        using var app = App();
        using var client = app.CreateClient();
        await client.GetStringAsync("/Account/Login", TestContext.Current.CancellationToken);
        var consent = SectionSwitchboard.SectionNameOf(typeof(Humans.Consent.Section));

        app.Services.GetRequiredService<LinkGenerator>()
            .GetPathByAction("Index", "Legal").Should().Be("/Regeln");
        var routes = app.Services.GetRequiredService<SectionRoutes>();
        routes.SectionOfUrl("/Regeln").Should().Be(consent);
        routes.SectionOfUrl("/Legal").Should().Be(consent);
        app.Services.GetRequiredService<IDeploymentPaths>().Problems(Map(("Legal", "Account")))
            .Should().ContainSingle().Which.Should().Contain("reserved");
    }

    [HumansFact]
    public async Task ThroughTheRealPipeline_ALinkIntoASwitchedOffSectionIsStillHidden()
    {
        using var app = App(SectionSwitchboard.SectionNameOf(typeof(Humans.Consent.Section)));
        using var client = app.CreateClient();

        var login = await client.GetStringAsync("/Account/Login", TestContext.Current.CancellationToken);

        login.Should().NotContain("href=\"/Regeln\"").And.NotContain("href=\"/Legal\"");
    }

    private sealed class FixedLinkGenerator(string path) : LinkGenerator
    {
        public string Path => path;

        public override string? GetPathByAddress<TAddress>(
            HttpContext httpContext, TAddress address, RouteValueDictionary values, RouteValueDictionary? ambientValues = null,
            PathString? pathBase = null, FragmentString fragment = default, LinkOptions? options = null) => path;

        public override string? GetPathByAddress<TAddress>(
            TAddress address, RouteValueDictionary values, PathString pathBase = default,
            FragmentString fragment = default, LinkOptions? options = null) => path;

        public override string? GetUriByAddress<TAddress>(
            HttpContext httpContext, TAddress address, RouteValueDictionary values, RouteValueDictionary? ambientValues = null,
            string? scheme = null, HostString? host = null, PathString? pathBase = null,
            FragmentString fragment = default, LinkOptions? options = null) => "https://example.org" + path;

        public override string? GetUriByAddress<TAddress>(
            TAddress address, RouteValueDictionary values, string scheme, HostString host, PathString pathBase = default,
            FragmentString fragment = default, LinkOptions? options = null) => "https://example.org" + path;
    }
}
