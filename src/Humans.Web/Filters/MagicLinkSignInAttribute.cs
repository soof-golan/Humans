using Humans.Web.Extensions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Humans.Web.Filters;

/// <summary>
/// Kiez Burn fork: answers 404 on a magic-link endpoint while magic-link sign-in is off, so links already sent and
/// hand-crafted requests are refused, not just the hidden form.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class MagicLinkSignInAttribute : Attribute, IResourceFilter
{
    public void OnResourceExecuting(ResourceExecutingContext context)
    {
        if (!context.HttpContext.RequestServices.GetRequiredService<IConfiguration>().IsMagicLinkSignInEnabled())
            context.Result = new NotFoundResult();
    }

    public void OnResourceExecuted(ResourceExecutedContext context)
    {
    }
}
