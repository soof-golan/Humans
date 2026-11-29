using Humans.Users.Contracts;
using Humans.Web.Controllers;
using Humans.Web.Extensions;
using Humans.Web.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Humans.Web.Filters;

/// <summary>
/// Kiez Burn fork: registered only with pretix sign-in. When pretix is the one way in, the login page goes straight to
/// pretix, which signs a visitor already signed in to the ticket shop back in without a click and returns them to the
/// page they asked for. The page still renders after a failed sign-in (<c>?error=</c>, so no loop), for crawlers
/// (link previews read its Open Graph tags), with the dev login panel, and when another provider is also offered.
/// </summary>
internal sealed class PretixOnlySignInFilter(
    IAuthenticationSchemeProvider schemes,
    IUserSignInService signIn,
    LinkGenerator links,
    IWebHostEnvironment environment,
    IConfiguration configuration) : IAsyncResourceFilter
{
    public async Task OnResourceExecutionAsync(ResourceExecutingContext context, ResourceExecutionDelegate next)
    {
        if (await ChallengesAsync(context))
        {
            var returnUrl = context.HttpContext.Request.Query["returnUrl"].ToString();
            var callback = links.GetPathByAction(
                context.HttpContext, nameof(AccountController.ExternalLoginCallback), "Account",
                new { returnUrl = string.IsNullOrEmpty(returnUrl) ? null : returnUrl });
            context.Result = new ChallengeResult(
                PretixSignInExtensions.Scheme,
                signIn.ConfigureExternalAuthenticationProperties(PretixSignInExtensions.Scheme, callback));
            return;
        }

        await next();
    }

    private async Task<bool> ChallengesAsync(ResourceExecutingContext context)
    {
        var request = context.HttpContext.Request;
        if (context.ActionDescriptor is not ControllerActionDescriptor action
            || action.ControllerTypeInfo.AsType() != typeof(AccountController)
            || !string.Equals(action.MethodInfo.Name, nameof(AccountController.Login), StringComparison.Ordinal)
            || !HttpMethods.IsGet(request.Method)
            || request.Query.ContainsKey("error")
            || context.HttpContext.User.Identity?.IsAuthenticated == true
            || (!environment.IsProduction() && configuration.GetValue<bool>("DevAuth:Enabled"))
            || UserAgentClassifier.Classify(request.Headers.UserAgent.ToString()).BotName is not null)
        {
            return false;
        }

        var offered = (await schemes.GetAllSchemesAsync()).Where(s => s.DisplayName is not null).ToList();
        return offered.Count == 1
            && string.Equals(offered[0].Name, PretixSignInExtensions.Scheme, StringComparison.Ordinal);
    }
}
