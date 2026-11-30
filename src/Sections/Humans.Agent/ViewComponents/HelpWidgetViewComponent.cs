using Humans.Agent.Services;
using Humans.Base.Interfaces;
using Humans.Issues.Contracts;
using Microsoft.AspNetCore.Mvc;

namespace Humans.Agent.ViewComponents;

/// <summary>The chrome slot invokes it unconditionally, so the sign-in gate lives here.</summary>
internal sealed class HelpWidgetViewComponent(IAgentSettingsService agent) : ViewComponent
{
    public IViewComponentResult Invoke()
    {
        if (UserClaimsPrincipal.Identity?.IsAuthenticated != true)
            return Content(string.Empty);

        var pagePath = Request.Path.Value ?? string.Empty;
        var agentAvailable = agent.Current.Enabled;
        // With Issues switched off its form is dropped, which would leave an empty dialog behind the menu item.
        var issuesAvailable = HttpContext.IsSwitchedOn(typeof(IIssueTriage));
        if (!agentAvailable && !issuesAvailable)
            return Content(string.Empty);

        return View(new HelpWidgetModel(pagePath, agentAvailable, issuesAvailable));
    }
}

internal sealed record HelpWidgetModel(string PagePath, bool AgentAvailable, bool IssuesAvailable);
