using System.Reflection;
using System.Security.Claims;
using AwesomeAssertions;
using Humans.Base.Hosting;
using Humans.Base.Interfaces;
using Humans.Base.Models;
using Humans.Base.ViewComponents;
using Humans.Web.Extensions;
using Humans.Web.Filters;
using Humans.Web.Tests.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewComponents;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Humans.Web.Tests.Filters;

/// <summary>
/// Kiez Burn collects no health data: switching off <c>Users/Medical</c> takes the member's medical page, the
/// reveal and the home to-do away and leaves the rest of the profile answering.
/// </summary>
public sealed class UsersMedicalSwitchTests(NoDatabaseFactory factory) : IClassFixture<NoDatabaseFactory>
{
    private const string Medical = "Users/Medical";

    private static readonly Assembly UsersAssembly = typeof(Humans.Users.Section).Assembly;

    private sealed class FixedSwitches(params string[] switchedOff) : ISectionSwitches
    {
        public ValueTask<IReadOnlySet<string>> GetSwitchedOffAsync(CancellationToken cancellationToken = default) =>
            ValueTask.FromResult<IReadOnlySet<string>>(new HashSet<string>(switchedOff, StringComparer.OrdinalIgnoreCase));
    }

    private sealed class FixedToDos(params ThingsToDoEntry[] entries) : ISectionThingsToDo
    {
        public ValueTask<IEnumerable<ThingsToDoEntry>> EntriesAsync(
            IServiceProvider services, ClaimsPrincipal user, CancellationToken ct = default) =>
            ValueTask.FromResult<IEnumerable<ThingsToDoEntry>>(entries);
    }

    private static Type UsersType(string name) =>
        UsersAssembly.GetTypes().Single(t => string.Equals(t.Name, name, StringComparison.Ordinal));

    private static async Task<bool> RunsAsync(string controller, string action, params string[] switchedOff)
    {
        var type = UsersType(controller);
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
    [InlineData("ProfileController", "Medical")]
    [InlineData("ProfileViewController", "RevealMedical")]
    public async Task OnResourceExecution_MedicalOff_MedicalAnswersNotFound(string controller, string action)
    {
        (await RunsAsync(controller, action, Medical)).Should().BeFalse();
        (await RunsAsync(controller, action)).Should().BeTrue();
    }

    [HumansTheory]
    [InlineData("ProfileController", "Index")]
    [InlineData("ProfileController", "Edit")]
    public async Task OnResourceExecution_MedicalOff_ProfileStillRuns(string controller, string action) =>
        (await RunsAsync(controller, action, Medical)).Should().BeTrue();

    /// <summary>The reveal card on someone else's profile hides with the part.</summary>
    [HumansFact]
    public void SwitchNameOf_MedicalConditionsService_IsTheMedicalPart() =>
        SectionSwitchboard.SwitchNameOf(UsersType("MedicalConditionsService")).Should().Be(Medical);

    /// <summary>The profile pages link to it with asp-action, so the tag helper drops the link by its URL.</summary>
    [HumansFact]
    public void SectionOfUrl_MedicalPage_MapsToThePart()
    {
        using var client = factory.CreateClient();
        var routes = factory.Services.GetRequiredService<SectionRoutes>();

        routes.SectionOfUrl("/Profile/Me/Medical").Should().Be(Medical);
        routes.SectionOfUrl("/Profile/Me").Should().Be("Users");
    }

    [HumansFact]
    public async Task Invoke_MedicalOff_DropsTheMedicalToDo()
    {
        using var client = factory.CreateClient();
        var request = new DefaultHttpContext
        {
            RequestServices = factory.Services,
            User = new ClaimsPrincipal(new ClaimsIdentity([], "test")),
        };
        request.SetSwitchedOffSections(new HashSet<string>([Medical], StringComparer.OrdinalIgnoreCase));
        var toDos = new FixedToDos(
            new ThingsToDoEntry("medical", "Medical", "", Controller: "Profile", Action: "Medical"),
            new ThingsToDoEntry("profile", "Profile", "", RawHref: "/Profile/Me/Edit"));
        var component = new ThingsToDoViewComponent([toDos], factory.Services, NullLogger<ThingsToDoViewComponent>.Instance)
        {
            ViewComponentContext = new ViewComponentContext { ViewContext = new ViewContext { HttpContext = request } },
        };

        var model = (ThingsToDoViewModel)((ViewViewComponentResult)await component.InvokeAsync()).ViewData!.Model!;

        model.Items.Select(i => i.Key).Should().Equal("profile");
    }

    /// <summary>The event form offers the part, and the save accepts it, because the catalog lists it.</summary>
    [HumansFact]
    public void Build_UsersSection_ListsMedicalPart() =>
        SectionCatalogBuilder.Build(SectionDiscoveryExtensions.ShippedSections(), [],
                new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal))
            .Sections.Single(s => string.Equals(s.Name, "Users", StringComparison.Ordinal))
            .SwitchableParts.Should().Contain(Medical);
}
