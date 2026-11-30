using System.Security.Claims;
using AwesomeAssertions;
using Humans.Agent.Domain;
using Humans.Agent.Models;
using Humans.Agent.Services;
using Humans.Agent.ViewComponents;
using Humans.Base.Interfaces;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewComponents;
using NodaTime;
using Xunit;

namespace Humans.Agent.Tests;

/// <summary>
/// With Issues switched off, its form is dropped from the page, so the widget must not offer "Create issue".
/// </summary>
public sealed class HelpWidgetViewComponentTests
{
    private sealed class FixedAgent(bool enabled) : IAgentSettingsService
    {
        public AgentSettingsDto Current { get; } = new(enabled, "claude-sonnet-4-6", 30, 10, 50000, 90, Instant.FromUtc(2026, 11, 30, 0, 0));

        public Task LoadAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task UpdateAsync(Action<AgentSettings> mutator, Guid actorUserId, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<AgentModelOptions> GetModelOptionsAsync(CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    private static IViewComponentResult Invoke(bool agentEnabled, params string[] switchedOff)
    {
        var http = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity([], "test")) };
        http.SetSwitchedOffSections(new HashSet<string>(switchedOff, StringComparer.OrdinalIgnoreCase));
        return new HelpWidgetViewComponent(new FixedAgent(agentEnabled))
        {
            ViewComponentContext = new ViewComponentContext { ViewContext = new ViewContext { HttpContext = http } },
        }.Invoke();
    }

    [HumansTheory]
    [InlineData(false)]
    [InlineData(true)]
    public void Invoke_IssuesSwitchedOn_OffersIssue(bool agentEnabled) =>
        ((HelpWidgetModel)((ViewViewComponentResult)Invoke(agentEnabled)).ViewData!.Model!).IssuesAvailable.Should().BeTrue();

    [HumansFact]
    public void Invoke_IssuesSwitchedOff_LeavesOnlyAgent() =>
        ((HelpWidgetModel)((ViewViewComponentResult)Invoke(true, "Issues")).ViewData!.Model!).IssuesAvailable.Should().BeFalse();

    [HumansFact]
    public void Invoke_NothingToOffer_RendersNothing() =>
        Invoke(false, "Issues").Should().BeOfType<ContentViewComponentResult>()
            .Which.Content.Should().BeEmpty();
}
