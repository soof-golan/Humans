using System.Reflection;
using System.Text.Encodings.Web;
using AwesomeAssertions;
using Humans.Base.Hosting;
using Humans.Base.Interfaces;
using Humans.Google.Contracts;
using Humans.Web.Extensions;
using Humans.Web.Filters;
using Humans.Web.Hosting;
using Humans.Web.Tests.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.ViewEngines;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewComponents;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Humans.Web.Tests.Filters;

/// <summary>
/// Kiez Burn runs no Google Workspace: switching Google off takes its pages and the Google features other sections
/// host (Teams' account provisioning, Governance's group and Drive files, Workgroups' group, Monitor's Drive check)
/// with it, and Google's view components render nothing wherever a view places them.
/// </summary>
public sealed class GoogleSwitchTests(NoDatabaseFactory factory) : IClassFixture<NoDatabaseFactory>
{
    private static readonly string Google = SectionSwitchboard.SectionNameOf(typeof(IGoogleService));

    private sealed class FixedSwitches(params string[] switchedOff) : ISectionSwitches
    {
        public ValueTask<IReadOnlySet<string>> GetSwitchedOffAsync(CancellationToken cancellationToken = default) =>
            ValueTask.FromResult<IReadOnlySet<string>>(new HashSet<string>(switchedOff, StringComparer.OrdinalIgnoreCase));
    }

    private static Type SectionType(Assembly section, string name) =>
        section.GetTypes().Single(t => string.Equals(t.Name, name, StringComparison.Ordinal));

    private static async Task<bool> RunsAsync(Assembly section, string controller, string action, params string[] switchedOff)
    {
        var type = SectionType(section, controller);
        var context = new ResourceExecutingContext(
            new ActionContext(
                new DefaultHttpContext(), new RouteData(),
                new ControllerActionDescriptor
                {
                    ControllerTypeInfo = type.GetTypeInfo(),
                    MethodInfo = type.GetMethods().First(m => string.Equals(m.Name, action, StringComparison.Ordinal)),
                }),
            [], []);
        var ran = false;

        await new SectionSwitchFilter(new FixedSwitches(switchedOff)).OnResourceExecutionAsync(context, () =>
        {
            ran = true;
            return Task.FromResult(new ResourceExecutedContext(context, []));
        });

        return ran && context.Result is null;
    }

    public static TheoryData<Assembly, string, string> GoogleFeatures => new()
    {
        { typeof(Humans.Google.Section).Assembly, "GoogleController", "Index" },
        { typeof(Humans.Google.Section).Assembly, "TeamResourcesController", "Index" },
        { typeof(Humans.Teams.Section).Assembly, "TeamAdminController", "ProvisionEmail" },
        { typeof(Humans.Governance.Section).Assembly, "GovernanceController", "SetGroup" },
        { typeof(Humans.Governance.Section).Assembly, "GovernanceController", "AddFile" },
        { typeof(Humans.Governance.Section).Assembly, "GovernanceController", "RemoveFile" },
        { typeof(Humans.Workgroups.Section).Assembly, "WorkgroupsAdminController", "GoogleGroup" },
        { typeof(Humans.Monitor.Section).Assembly, "MonitorController", "CheckDriveActivity" },
    };

    [HumansTheory]
    [MemberData(nameof(GoogleFeatures))]
    public async Task OnResourceExecution_GoogleOff_GoogleFeatureAnswersNotFound(Assembly section, string controller, string action)
    {
        (await RunsAsync(section, controller, action, Google)).Should().BeFalse();
        (await RunsAsync(section, controller, action)).Should().BeTrue();
    }

    [HumansTheory]
    [InlineData("TeamAdminController", "Members")]
    [InlineData("TeamController", "Index")]
    public async Task OnResourceExecution_GoogleOff_TeamsPagesStillRun(string controller, string action) =>
        (await RunsAsync(typeof(Humans.Teams.Section).Assembly, controller, action, Google)).Should().BeTrue();

    [HumansFact]
    public async Task OnResourceExecution_TeamsOff_ProvisionEmailAnswersNotFound() =>
        (await RunsAsync(typeof(Humans.Teams.Section).Assembly, "TeamAdminController", "ProvisionEmail", "Teams"))
            .Should().BeFalse();

    /// <summary>The provisioning form on Manage Members posts here, so the tag helper drops it.</summary>
    [HumansFact]
    public void SectionOfUrl_ProvisionEmail_JoinsTeamsToGoogle()
    {
        using var client = factory.CreateClient();
        var routes = factory.Services.GetRequiredService<SectionRoutes>();

        routes.SectionOfUrl($"/Teams/crew/Members/{Guid.NewGuid()}/ProvisionEmail").Should().Be($"Teams+{Google}");
        routes.SectionOfUrl("/Teams/crew/Members").Should().Be("Teams");
    }

    /// <summary>Teams has no part of its own, so the event form offers none.</summary>
    [HumansFact]
    public void Build_TeamsSection_ListsNoParts() =>
        SectionCatalogBuilder.Build(SectionDiscoveryExtensions.ShippedSections(), [],
                new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal))
            .Sections.Single(s => string.Equals(s.Name, "Teams", StringComparison.Ordinal))
            .SwitchableParts.Should().BeEmpty();

    private sealed class WritesMarker : IViewComponentInvokerFactory, IViewComponentInvoker
    {
        public IViewComponentInvoker CreateInstance(ViewComponentContext context) => this;

        public Task InvokeAsync(ViewComponentContext context) => context.Writer.WriteAsync("rendered");
    }

    private sealed class NoView : IView
    {
        public string Path => "";

        public Task RenderAsync(ViewContext context) => Task.CompletedTask;
    }

    private sealed class NoTempData : ITempDataProvider
    {
        public IDictionary<string, object> LoadTempData(HttpContext context) =>
            new Dictionary<string, object>(StringComparer.Ordinal);

        public void SaveTempData(HttpContext context, IDictionary<string, object> values) { }
    }

    private static async Task<string> RenderAsync(IViewComponentInvokerFactory invokers, params string[] switchedOff)
    {
        var request = new DefaultHttpContext();
        request.SetSwitchedOffSections(new HashSet<string>(switchedOff, StringComparer.OrdinalIgnoreCase));
        using var writer = new StringWriter();
        var context = new ViewComponentContext(
            new ViewComponentDescriptor { TypeInfo = typeof(Humans.Google.ViewComponents.WorkspaceIdentityViewComponent).GetTypeInfo() },
            new Dictionary<string, object?>(StringComparer.Ordinal), HtmlEncoder.Default,
            new ViewContext(
                new ActionContext(request, new RouteData(), new ActionDescriptor()),
                new NoView(),
                new ViewDataDictionary(new EmptyModelMetadataProvider(), new ModelStateDictionary()),
                new TempDataDictionary(request, new NoTempData()),
                writer,
                new HtmlHelperOptions()),
            writer);

        await invokers.CreateInstance(context).InvokeAsync(context);
        return writer.ToString();
    }

    [HumansFact]
    public async Task CreateInstance_GoogleOff_GoogleComponentRendersNothing()
    {
        var invokers = new SwitchedOffViewComponents(new WritesMarker());

        (await RenderAsync(invokers, Google)).Should().BeEmpty();
        (await RenderAsync(invokers, "Cantina")).Should().Be("rendered");
    }

    [HumansFact]
    public void CreateInstance_TheApp_ResolvesSwitchAwareFactory()
    {
        using var client = factory.CreateClient();

        factory.Services.GetRequiredService<IViewComponentInvokerFactory>().Should().BeOfType<SwitchedOffViewComponents>();
    }
}
