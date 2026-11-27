using Humans.Web.Controllers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Humans.Web.Filters;

/// <summary>
/// Kiez Burn fork: registered only with pretix sign-in, where the ticket shop account is the one way in. The email
/// sign-in-link actions answer 404, so links already sent and hand-crafted requests are refused too. Kept outside
/// <see cref="AccountController"/> so upstream edits to it merge cleanly; a renamed action fails the build here.
/// </summary>
internal sealed class SignInLinksOffFilter : IResourceFilter
{
    internal static readonly IReadOnlySet<string> Actions = new HashSet<string>(StringComparer.Ordinal)
    {
        nameof(AccountController.SignInLinkRequest),
        nameof(AccountController.SignInLinkConfirm),
        nameof(AccountController.SignInLink),
        nameof(AccountController.SignInLinkSignup),
        nameof(AccountController.CompleteSignup),
    };

    public void OnResourceExecuting(ResourceExecutingContext context)
    {
        if (context.ActionDescriptor is ControllerActionDescriptor action
            && action.ControllerTypeInfo.AsType() == typeof(AccountController)
            && Actions.Contains(action.MethodInfo.Name))
        {
            context.Result = new NotFoundResult();
        }
    }

    public void OnResourceExecuted(ResourceExecutedContext context)
    {
    }
}
