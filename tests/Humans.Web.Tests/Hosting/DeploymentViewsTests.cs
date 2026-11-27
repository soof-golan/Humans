using AwesomeAssertions;
using Humans.Web.Hosting;
using Microsoft.AspNetCore.Mvc.Razor;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Humans.Web.Tests.Hosting;

public sealed class DeploymentViewsTests
{
    [HumansFact]
    public void Expander_SearchesTheDeploymentsCopiesFirst()
    {
        var locations = new DeploymentViews.Expander("kiezburn")
            .ExpandViewLocations(null!, ["/Views/{1}/{0}.cshtml", "/Views/Shared/{0}.cshtml"]);

        locations.Should().Equal(
            "/Views/Branding/kiezburn/{1}/{0}.cshtml",
            "/Views/Branding/kiezburn/Shared/{0}.cshtml",
            "/Views/{1}/{0}.cshtml",
            "/Views/Shared/{0}.cshtml");
    }

    [HumansFact]
    public void AddDeploymentViews_NoName_AddsNoExpander()
    {
        Expanders(null).Should().NotContain(e => e is DeploymentViews.Expander);
    }

    [HumansFact]
    public void AddDeploymentViews_PathLikeName_IsRefused()
    {
        var act = () => Expanders("../Shared");

        act.Should().Throw<InvalidOperationException>();
    }

    private static IList<IViewLocationExpander> Expanders(string? name)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection([new("Branding:Views", name)])
            .Build();
        using var provider = new ServiceCollection().AddOptions()
            .AddDeploymentViews(configuration).BuildServiceProvider();
        return provider.GetRequiredService<IOptions<RazorViewEngineOptions>>().Value.ViewLocationExpanders;
    }
}
