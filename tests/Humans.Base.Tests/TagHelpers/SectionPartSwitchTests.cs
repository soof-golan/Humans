using System.Reflection;
using AwesomeAssertions;
using Humans.Base.Attributes;
using Humans.Base.Hosting;
using Humans.Base.Interfaces;
using Humans.Base.TagHelpers;
using Humans.Base.ViewComponents;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Razor.TagHelpers;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Humans.Base.Tests.TagHelpers;

/// <summary>
/// A section part (<see cref="SectionPartAttribute"/>) switches off on its own; this test assembly is the section.
/// </summary>
public class SectionPartSwitchTests
{
    private static readonly string Section = SectionSwitchboard.SectionNameOf(typeof(SectionPartSwitchTests));
    private static readonly string Part = $"{Section}/Manage";

    private sealed class MixedController
    {
        public void Browse() { }

        [SectionPart("Manage")]
        public void Submit() { }
    }

    [SectionPart("Manage")]
    private sealed class ManageController
    {
        public void Index() { }
    }

    private static MethodInfo Action(string name) => typeof(MixedController).GetMethod(name)!;

    private static RouteEndpoint Endpoint(string template, string controller, Type type, MethodInfo method) =>
        new(
            _ => Task.CompletedTask,
            RoutePatternFactory.Parse(template),
            0,
            new EndpointMetadataCollection(new ControllerActionDescriptor
            {
                ControllerName = controller,
                ActionName = method.Name,
                ControllerTypeInfo = type.GetTypeInfo(),
                MethodInfo = method,
            }),
            template);

    private static readonly SectionRoutes Routes = new(new DefaultEndpointDataSource(
        Endpoint("Mixed/Browse", "Mixed", typeof(MixedController), Action("Browse")),
        Endpoint("Mixed/Submit", "Mixed", typeof(MixedController), Action("Submit")),
        Endpoint("Manage", "Manage", typeof(ManageController), typeof(ManageController).GetMethod("Index")!)));

    private static HttpContext Request(params string[] switchedOff)
    {
        var httpContext = new DefaultHttpContext
        {
            RequestServices = new ServiceCollection().AddSingleton(Routes).BuildServiceProvider(),
        };
        httpContext.SetSwitchedOffSections(new HashSet<string>(switchedOff, StringComparer.OrdinalIgnoreCase));
        return httpContext;
    }

    [HumansFact]
    public void SwitchNameOf_PartedMember_AppendsPart()
    {
        SectionSwitchboard.SwitchNameOf(typeof(MixedController), Action("Submit")).Should().Be(Part);
        SectionSwitchboard.SwitchNameOf(typeof(ManageController)).Should().Be(Part);
        SectionSwitchboard.SwitchNameOf(typeof(MixedController), Action("Browse")).Should().Be(Section);
    }

    [HumansFact]
    public void IsSwitchedOff_PartOff_LeavesRestOfSectionOn()
    {
        var switchedOff = new HashSet<string>([Part], StringComparer.OrdinalIgnoreCase);

        switchedOff.IsSwitchedOff(Part).Should().BeTrue();
        switchedOff.IsSwitchedOff(Section).Should().BeFalse();
    }

    [HumansFact]
    public void IsSwitchedOff_SectionOff_TakesItsPartsWithIt() =>
        new HashSet<string>([Section], StringComparer.OrdinalIgnoreCase).IsSwitchedOff(Part).Should().BeTrue();

    [HumansFact]
    public void SectionOfAction_ControllerSplitAcrossParts_ResolvesPerAction()
    {
        Routes.SectionOfController("Mixed").Should().BeNull();
        Routes.SectionOfController("Manage").Should().Be(Part);
        Routes.SectionOfAction("Mixed", "Browse").Should().Be(Section);
        Routes.SectionOfAction("mixed", "submit").Should().Be(Part);
        Routes.SectionOfUrl("/Mixed/Submit").Should().Be(Part);
    }

    [HumansFact]
    public void IsSwitchedOff_NavEntryIntoOffPart_ReturnsTrue()
    {
        var request = Request(Part);

        SectionRoutes.IsSwitchedOff(request, "Mixed", "Submit").Should().BeTrue();
        SectionRoutes.IsSwitchedOff(request, "Mixed", "Browse").Should().BeFalse();
        SectionRoutes.IsSwitchedOff(Request(), "Mixed", "Submit").Should().BeFalse();
    }

    private static TagHelperOutput Link(HttpContext request, string href)
    {
        var output = new TagHelperOutput("a", new TagHelperAttributeList { { "href", href } },
            (_, _) => Task.FromResult<TagHelperContent>(new DefaultTagHelperContent()));
        new SectionLinkTagHelper { Controller = "Mixed", ViewContext = new ViewContext { HttpContext = request } }
            .Process(new TagHelperContext(new TagHelperAttributeList(), new Dictionary<object, object>(), "link"), output);
        return output;
    }

    /// <summary>The controller names no one switch, so the generated URL decides.</summary>
    [HumansFact]
    public void Process_LinkIntoSwitchedOffPart_IsDropped()
    {
        Link(Request(Part), "/Mixed/Submit").TagName.Should().BeNull();
        Link(Request(Part), "/Mixed/Browse").TagName.Should().Be("a");
    }

    [HumansFact]
    public void WithoutStrayDividers_EmptiedRun_LeavesOneDividerBetweenEntries()
    {
        var divider = new MemberNavItem("", Divider: true);
        var browse = new MemberNavItem("Browse");
        var settings = new MemberNavItem("Settings");

        SectionNavViewComponent.WithoutStrayDividers([divider, browse, divider, divider, settings, divider])
            .Should().Equal(browse, divider, settings);
        SectionNavViewComponent.WithoutStrayDividers([divider, divider]).Should().BeEmpty();
    }
}
