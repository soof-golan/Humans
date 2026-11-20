using System.Reflection;
using AwesomeAssertions;
using Humans.Base.Hosting;
using Humans.Base.Interfaces;
using Humans.Base.TagHelpers;
using Microsoft.AspNetCore.Html;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Razor.TagHelpers;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;
using Microsoft.Extensions.DependencyInjection;

namespace Humans.Base.Tests.TagHelpers;

/// <summary>
/// A deployment that shows <c>/Crews</c> for <c>/Teams</c>: a literal link is written with the deployment's segment,
/// and a link carrying it is still known as a link into the section at <c>/Teams</c>.
/// </summary>
public class DeploymentPathLinkTests
{
    private static readonly string Section = SectionSwitchboard.SectionNameOf(typeof(DeploymentPathLinkTests));
    private static readonly FakePaths Paths = new(new(StringComparer.OrdinalIgnoreCase) { ["Teams"] = "Crews" });

    private static readonly SectionRoutes Routes = new(
        new DefaultEndpointDataSource(new RouteEndpoint(
            _ => Task.CompletedTask,
            RoutePatternFactory.Parse("Teams/{slug?}"),
            0,
            new EndpointMetadataCollection(new ControllerActionDescriptor
            {
                ControllerName = "Team",
                ControllerTypeInfo = typeof(DeploymentPathLinkTests).GetTypeInfo(),
            }),
            "Teams")),
        Paths);

    private static TagHelperOutput Link(object href, bool withPaths = true, bool sectionOff = false, string name = "href")
    {
        var services = new ServiceCollection().AddSingleton(Routes);
        if (withPaths)
            services.AddSingleton<IDeploymentPaths>(Paths);
        var http = new DefaultHttpContext { RequestServices = services.BuildServiceProvider() };
        http.Request.PathBase = "/humans";
        if (sectionOff)
            http.SetSwitchedOffSections(new HashSet<string>(StringComparer.OrdinalIgnoreCase) { Section });

        var output = new TagHelperOutput(name is "href" ? "a" : "form", [new TagHelperAttribute(name, href)],
            (_, _) => Task.FromResult<TagHelperContent>(new DefaultTagHelperContent()));
        new SectionLinkTagHelper { ViewContext = new ViewContext { HttpContext = http } }.Process(
            new TagHelperContext([], new Dictionary<object, object>(), "link"), output);
        return output;
    }

    [HumansFact]
    public void ALiteralLink_IsWrittenWithTheDeploymentsSegment()
    {
        Link("/Teams/kitchen?tab=members#roster").Attributes["href"].Value.Should().Be("/Crews/kitchen?tab=members#roster");
        Link("/humans/Teams").Attributes["href"].Value.Should().Be("/humans/Crews");
        Link("/Teams/Join", name: "action").Attributes["action"].Value.Should().Be("/Crews/Join");
    }

    [HumansFact]
    public void MarkupStaysMarkup_AndAnythingElseIsLeftAsWritten()
    {
        var encoded = Link(new HtmlString("/Teams?a=1&amp;b=2")).Attributes["href"].Value;
        encoded.Should().BeOfType<HtmlString>().Which.Value.Should().Be("/Crews?a=1&amp;b=2");

        Link("/Profile/7").Attributes["href"].Value.Should().Be("/Profile/7");
        Link("https://example.org/Teams").Attributes["href"].Value.Should().Be("https://example.org/Teams");
        Link("/Crews/kitchen").Attributes["href"].Value.Should().Be("/Crews/kitchen", "a generated link is already mapped");
        Link("/Teams/kitchen", withPaths: false).Attributes["href"].Value.Should().Be("/Teams/kitchen");
    }

    [HumansFact]
    public void ALinkCarryingTheDeploymentsSegment_StillResolvesToItsSection()
    {
        Routes.SectionOfUrl("/Crews/kitchen").Should().Be(Section);
        Routes.SectionOfUrl("/humans/crews", "/humans").Should().Be(Section);
        Routes.SectionOfUrl("/Teams/kitchen").Should().Be(Section);
        Routes.SectionOfUrl("/Elsewhere").Should().BeNull();
    }

    [HumansFact]
    public void ALinkIntoASwitchedOffSection_IsStillDropped_HoweverItIsWritten()
    {
        Link("/Teams/kitchen", sectionOff: true).TagName.Should().BeNull();
        Link("/Crews/kitchen", sectionOff: true).TagName.Should().BeNull();
        Link("/Profile/7", sectionOff: true).TagName.Should().Be("a");
    }

    private sealed class FakePaths(Dictionary<string, string> map) : IDeploymentPaths
    {
        public bool IsEmpty => map.Count == 0;

        public string ToDeployment(string url, PathString pathBase = default)
        {
            var prefix = pathBase.HasValue && url.StartsWith(pathBase.Value + "/", StringComparison.OrdinalIgnoreCase)
                ? pathBase.Value!
                : "";
            foreach (var (from, to) in map)
            {
                var start = prefix + "/" + from;
                if (url.StartsWith(start, StringComparison.OrdinalIgnoreCase)
                    && (url.Length == start.Length || "/?#".Contains(url[start.Length], StringComparison.Ordinal)))
                    return prefix + "/" + to + url[start.Length..];
            }

            return url;
        }

        public bool TryToCanonical(PathString path, out PathString canonical)
        {
            canonical = path;
            foreach (var (from, to) in map)
            {
                if (path.StartsWithSegments("/" + to, StringComparison.OrdinalIgnoreCase, out var rest))
                {
                    canonical = new PathString("/" + from).Add(rest);
                    return true;
                }
            }

            return false;
        }

        public IReadOnlyList<string> Problems(IReadOnlyDictionary<string, string> paths) => [];
    }
}
