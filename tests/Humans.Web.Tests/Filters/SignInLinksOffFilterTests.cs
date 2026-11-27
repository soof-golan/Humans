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

public sealed class SignInLinksOffFilterTests
{
    [HumansFact]
    public void Filter_RefusesOnlySignInLinkActions()
    {
        var refused = typeof(AccountController)
            .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(m => Run(m) is NotFoundResult)
            .Select(m => m.Name)
            .Distinct(StringComparer.Ordinal);

        refused.Should().BeEquivalentTo(
            "SignInLinkRequest", "SignInLinkConfirm", "SignInLink", "SignInLinkSignup", "CompleteSignup");
    }

    private static IActionResult? Run(MethodInfo method)
    {
        var context = new ResourceExecutingContext(
            new ActionContext(
                new DefaultHttpContext(), new RouteData(),
                new ControllerActionDescriptor
                {
                    ControllerTypeInfo = typeof(AccountController).GetTypeInfo(),
                    MethodInfo = method,
                }),
            [], []);
        new SignInLinksOffFilter().OnResourceExecuting(context);
        return context.Result;
    }
}
