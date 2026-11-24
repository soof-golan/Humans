using AwesomeAssertions;
using Humans.Base.Interfaces;
using Humans.Web.Middleware;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Humans.Web.Tests.Middleware;

public sealed class CspNonceMiddlewareTests
{
    [HumansFact]
    public async Task ReExecutedRequest_CarriesOneCsp_WithTheNonceThePageRenders()
    {
        // UseStatusCodePagesWithReExecute runs the pipeline again on the same response for a 404/403 page.
        var context = new DefaultHttpContext { RequestServices = new ServiceCollection().BuildServiceProvider() };
        var middleware = new CspNonceMiddleware(_ => Task.CompletedTask);

        await middleware.InvokeAsync(context);
        await middleware.InvokeAsync(context);

        var csp = context.Response.Headers.ContentSecurityPolicy;
        csp.Count.Should().Be(1);
        csp.ToString().Should().Contain($"'nonce-{context.Items["CspNonce"]}'");
    }

    [HumansFact]
    public async Task NoEmbeddedSite_SendsNoFrameSrc_AndKeepsGeolocationOff()
    {
        var context = await RunAsync();

        var csp = Csp(context);
        csp.Should().NotContain("frame-src", because: "default-src 'self' then blocks every external frame");
        csp.Should().StartWith("default-src 'self'; ").And.EndWith("worker-src blob:; frame-ancestors 'none'");
        FrameOrigins.PermissionsPolicy(context.RequestServices)
            .Should().Be("geolocation=(), microphone=(), camera=(self)");
    }

    [HumansFact]
    public async Task EmbeddedSite_IsAllowedByOriginOnly()
    {
        var context = await RunAsync("https://placement.example.org/site/1?x=1#y");

        Csp(context).Should().EndWith(
            "worker-src blob:; frame-src 'self' https://placement.example.org; frame-ancestors 'none'");
        FrameOrigins.PermissionsPolicy(context.RequestServices)
            .Should().Be("geolocation=(\"https://placement.example.org\"), microphone=(), camera=(self)");
    }

    [HumansFact]
    public async Task SeveralSites_AreListedOnce_AndBadOnesDropped()
    {
        var context = await RunAsync(
            "https://a.example.org/x", "http://plain.example.org", "https://A.example.org:443/y", "https://b.example.org:8443");

        Csp(context).Should().Contain("; frame-src 'self' https://a.example.org https://b.example.org:8443; ");
    }

    [HumansTheory]
    [InlineData("https://map.example.org", "https://map.example.org")]
    [InlineData("https://MAP.example.org:443/path?q=1#f", "https://map.example.org")]
    [InlineData("https://map.example.org:8443/", "https://map.example.org:8443")]
    [InlineData("https://user:secret@map.example.org/", "https://map.example.org")]
    [InlineData("https://bücher.example/", "https://xn--bcher-kva.example")]
    [InlineData("http://map.example.org", null)]
    [InlineData("//map.example.org", null)]
    [InlineData("map.example.org", null)]
    [InlineData("javascript:alert(1)", null)]
    [InlineData("https://[::1]/", null)]
    [InlineData("https://map.example.org; script-src *", null)]
    [InlineData("https://map.example.org\r\nSet-Cookie: a=b", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void ToOrigin_YieldsACleanHttpsOriginOrNothing(string? address, string? expected)
    {
        var origin = FrameOrigins.ToOrigin(address);

        origin.Should().Be(expected);
        if (origin is not null)
            origin.Should().MatchRegex(@"\Ahttps://[a-z0-9.-]+(:[0-9]+)?\z");
    }

    private static string Csp(HttpContext context) =>
        context.Response.Headers.ContentSecurityPolicy.Should().ContainSingle().Subject!;

    private static async Task<HttpContext> RunAsync(params string[] frameSources)
    {
        var services = new ServiceCollection();
        if (frameSources.Length > 0)
            services.AddSingleton<ISectionFrameSources>(new Frames(frameSources));
        var context = new DefaultHttpContext { RequestServices = services.BuildServiceProvider() };

        await new CspNonceMiddleware(_ => Task.CompletedTask).InvokeAsync(context);
        return context;
    }

    private sealed class Frames(string[] sources) : ISectionFrameSources
    {
        public IEnumerable<string> FrameSources(IServiceProvider services) => sources;
    }
}
