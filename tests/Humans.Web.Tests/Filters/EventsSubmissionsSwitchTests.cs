using System.Reflection;
using AwesomeAssertions;
using Humans.Base.Hosting;
using Humans.Base.Interfaces;
using Humans.Web.Extensions;
using Humans.Web.Filters;
using Humans.Web.Tests.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Humans.Web.Tests.Filters;

/// <summary>
/// Kiez Burn runs Events as its programme: switching off <c>Events/Submissions</c> leaves the approved programme
/// answering and takes submitting, My Submissions, moderation and the admin pages away.
/// </summary>
public sealed class EventsSubmissionsSwitchTests(NoDatabaseFactory factory) : IClassFixture<NoDatabaseFactory>
{
    private const string Events = "Events";
    private const string Submissions = "Events/Submissions";

    private static readonly Assembly EventsAssembly = typeof(Humans.Events.Section).Assembly;

    private sealed class FixedSwitches(params string[] switchedOff) : ISectionSwitches
    {
        public ValueTask<IReadOnlySet<string>> GetSwitchedOffAsync(CancellationToken cancellationToken = default) =>
            ValueTask.FromResult<IReadOnlySet<string>>(new HashSet<string>(switchedOff, StringComparer.OrdinalIgnoreCase));
    }

    private static Type EventsType(string name) =>
        EventsAssembly.GetTypes().Single(t => string.Equals(t.Name, name, StringComparison.Ordinal));

    private static async Task<bool> RunsAsync(string controller, string action, params string[] switchedOff)
    {
        var type = EventsType(controller);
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

    [HumansTheory]
    [InlineData("EventsController", "Browse")]
    [InlineData("EventsController", "Schedule")]
    [InlineData("EventsApiController", "GetEvents")]
    [InlineData("EventsApiController", "AddFavourite")]
    public async Task OnResourceExecution_SubmissionsOff_ProgrammeStillRuns(string controller, string action) =>
        (await RunsAsync(controller, action, Submissions)).Should().BeTrue();

    /// <summary>Closing submissions must leave the admins their tools, the import among them.</summary>
    [HumansTheory]
    [InlineData("EventsModerationController", "Index")]
    [InlineData("EventsAdminController", "Categories")]
    [InlineData("EventsDashboardController", "Index")]
    [InlineData("EventsExportController", "Index")]
    [InlineData("EventsImportController", "Index")]
    [InlineData("EventsImportController", "Example")]
    [InlineData("EventsImportController", "Import")]
    public async Task OnResourceExecution_SubmissionsOff_AdminToolsStillRun(string controller, string action) =>
        (await RunsAsync(controller, action, Submissions)).Should().BeTrue();

    [HumansTheory]
    [InlineData("EventsModerationController", "Index")]
    [InlineData("EventsImportController", "Import")]
    public async Task OnResourceExecution_EventsOff_AdminToolsAnswerNotFound(string controller, string action) =>
        (await RunsAsync(controller, action, Events)).Should().BeFalse();

    [HumansTheory]
    [InlineData("EventsController", "MySubmissions")]
    [InlineData("EventsController", "Submit")]
    [InlineData("EventsController", "Edit")]
    [InlineData("EventsController", "BarrioSubmit")]
    [InlineData("EventsController", "BulkUploadImport")]
    public async Task OnResourceExecution_SubmissionsOff_ManageAnswersNotFound(string controller, string action) =>
        (await RunsAsync(controller, action, Submissions)).Should().BeFalse();

    [HumansFact]
    public async Task OnResourceExecution_EventsOff_ProgrammeAnswersNotFound() =>
        (await RunsAsync("EventsController", "Browse", Events)).Should().BeFalse();

    [HumansTheory]
    [InlineData("/Events/Browse", Events)]
    [InlineData("/Events/Schedule", Events)]
    [InlineData("/api/events/events", Events)]
    [InlineData("/Events/MySubmissions", Submissions)]
    [InlineData("/Events/Submit", Submissions)]
    [InlineData("/Events/Barrio/kitchen/Submit", Submissions)]
    [InlineData("/Events/Moderate", Events)]
    [InlineData("/Events/Admin/Categories", Events)]
    [InlineData("/Events/Import", Events)]
    public void SectionOfUrl_EventsRoute_MapsToItsSwitch(string url, string expected)
    {
        using var client = factory.CreateClient();

        factory.Services.GetRequiredService<SectionRoutes>().SectionOfUrl(url).Should().Be(expected);
    }

    /// <summary>The member and admin nav entries name their target by controller and action.</summary>
    [HumansFact]
    public void IsSwitchedOff_SubmissionsOff_DropsOnlyMemberSubmissionEntries()
    {
        using var client = factory.CreateClient();
        var request = new DefaultHttpContext { RequestServices = factory.Services };
        request.SetSwitchedOffSections(new HashSet<string>([Submissions], StringComparer.OrdinalIgnoreCase));

        SectionRoutes.IsSwitchedOff(request, "Events", "Browse").Should().BeFalse();
        SectionRoutes.IsSwitchedOff(request, "Events", "Schedule").Should().BeFalse();
        SectionRoutes.IsSwitchedOff(request, "Events", "MySubmissions").Should().BeTrue();
        SectionRoutes.IsSwitchedOff(request, "EventsModeration", "Index").Should().BeFalse();
    }

    [HumansFact]
    public void SwitchNameOf_GuideSettingsTab_IsEventsItself() =>
        SectionSwitchboard.SwitchNameOf(EventsType("EventGuideSettingsTabViewComponent")).Should().Be(Events);

    /// <summary>The event form offers the part, and the save accepts it, because the catalog lists it.</summary>
    [HumansFact]
    public void Build_EventsSection_ListsSubmissionsPart() =>
        SectionCatalogBuilder.Build(SectionDiscoveryExtensions.ShippedSections(), [],
                new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal))
            .Sections.Single(s => string.Equals(s.Name, Events, StringComparison.Ordinal))
            .SwitchableParts.Should().Equal(Submissions);
}
