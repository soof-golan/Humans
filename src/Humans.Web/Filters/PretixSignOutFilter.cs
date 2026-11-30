using Humans.Web.Controllers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Humans.Web.Filters;

/// <summary>
/// Kiez Burn fork: registered only with pretix sign-in. After Humans signs a member out, logout carries on to pretix's
/// own customer logout, which ends the ticket shop session too; otherwise the next sign-in would put them straight
/// back in without a click (<see cref="PretixOnlySignInFilter"/>). pretix publishes no OpenID Connect end-session
/// endpoint and won't redirect back to another host, so the member lands on the ticket shop.
/// </summary>
internal sealed class PretixSignOutFilter(string authority) : IActionFilter
{
    private readonly string _logoutUrl = authority.TrimEnd('/') + "/account/logout";

    public void OnActionExecuting(ActionExecutingContext context)
    {
    }

    public void OnActionExecuted(ActionExecutedContext context)
    {
        if (context.Exception is null
            && context.Result is RedirectToActionResult
            && context.ActionDescriptor is ControllerActionDescriptor action
            && action.ControllerTypeInfo.AsType() == typeof(AccountController)
            && string.Equals(action.MethodInfo.Name, nameof(AccountController.Logout), StringComparison.Ordinal))
        {
            context.Result = new RedirectResult(_logoutUrl);
        }
    }
}
