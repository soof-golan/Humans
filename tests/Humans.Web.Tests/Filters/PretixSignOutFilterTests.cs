using System.Reflection;
using AwesomeAssertions;
using Humans.Web.Controllers;
using Humans.Web.Filters;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;

namespace Humans.Web.Tests.Filters;

public sealed class PretixSignOutFilterTests
{
    private static IActionResult Run(string action)
    {
        var context = new ActionExecutedContext(
            new ActionContext(
                new DefaultHttpContext(), new RouteData(),
                new ControllerActionDescriptor
                {
                    ControllerTypeInfo = typeof(AccountController).GetTypeInfo(),
                    MethodInfo = typeof(AccountController).GetMethods().First(m => string.Equals(m.Name, action, StringComparison.Ordinal)),
                }),
            [], null!)
        {
            Result = new RedirectToActionResult("Index", "Home", null),
        };
        new PretixSignOutFilter("https://tickets.example.org/").OnActionExecuted(context);
        return context.Result;
    }

    [HumansFact]
    public void OnActionExecuted_Logout_RedirectsToPretixLogout() =>
        Run(nameof(AccountController.Logout)).Should().BeOfType<RedirectResult>()
            .Which.Url.Should().Be("https://tickets.example.org/account/logout");

    [HumansFact]
    public void OnActionExecuted_OtherAction_KeepsItsRedirect() =>
        Run(nameof(AccountController.ExternalLoginCallback)).Should().BeOfType<RedirectToActionResult>();
}
