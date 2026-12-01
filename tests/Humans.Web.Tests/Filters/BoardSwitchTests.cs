using System.Reflection;
using AwesomeAssertions;
using Humans.Base.Hosting;
using Humans.Base.Interfaces;
using Humans.Web.Filters;
using Humans.Web.Tests.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Humans.Web.Tests.Filters;

/// <summary>
/// Kiez Burn switches Governance off but still has a Board: the Board page and its seat editing keep answering, and
/// keep their links, while the rest of Governance goes.
/// </summary>
public sealed class BoardSwitchTests(NoDatabaseFactory factory) : IClassFixture<NoDatabaseFactory>
{
    private static readonly string Governance = SectionSwitchboard.SectionNameOf(typeof(Humans.Governance.Section));

    private sealed class FixedSwitches(params string[] switchedOff) : ISectionSwitches
    {
        public ValueTask<IReadOnlySet<string>> GetSwitchedOffAsync(CancellationToken cancellationToken = default) =>
            ValueTask.FromResult<IReadOnlySet<string>>(new HashSet<string>(switchedOff, StringComparer.OrdinalIgnoreCase));
    }

    private static async Task<bool> RunsAsync(string controller, string action, params string[] switchedOff)
    {
        var type = typeof(Humans.Governance.Section).Assembly.GetTypes()
            .Single(t => string.Equals(t.Name, controller, StringComparison.Ordinal));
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
    [InlineData("Board")]
    [InlineData("AddBoardMember")]
    [InlineData("EndBoardMember")]
    [InlineData("SetBoardPosition")]
    public async Task OnResourceExecution_GovernanceOff_BoardEditingStillRuns(string action) =>
        (await RunsAsync("GovernanceController", action, Governance)).Should().BeTrue();

    [HumansTheory]
    [InlineData("GovernanceController", "Index")]
    [InlineData("GovernanceController", "Body")]
    [InlineData("GovernanceApplicationsController", "Admin")]
    [InlineData("GovernanceVotesAdminController", "Index")]
    public async Task OnResourceExecution_GovernanceOff_OtherPagesAnswerNotFound(string controller, string action)
    {
        (await RunsAsync(controller, action, Governance)).Should().BeFalse();
        (await RunsAsync(controller, action)).Should().BeTrue();
    }

    /// <summary>
    /// The Board page's forms, and Auth's add-role page link to it by URL; the other bodies' pages and Governance's
    /// index lose theirs.
    /// </summary>
    [HumansFact]
    public void SectionOfUrl_GovernanceOff_KeepsOnlyTheBoardsLinks()
    {
        using var client = factory.CreateClient();
        var routes = factory.Services.GetRequiredService<SectionRoutes>();
        var off = new HashSet<string>([Governance], StringComparer.OrdinalIgnoreCase);

        routes.SectionOfController("Governance").Should().BeNull("its links fall back to the URL they generate");
        foreach (var url in new[] { "/Governance/Board", "/Governance/Board/Add", "/Governance/Board/End", "/Governance/Board/Position" })
            off.IsSwitchedOff(routes.SectionOfUrl(url)).Should().BeFalse(url);
        foreach (var url in new[] { "/Governance", "/Governance/Asociados", "/Governance/Colaboradores" })
            off.IsSwitchedOff(routes.SectionOfUrl(url)).Should().BeTrue(url);
    }
}
