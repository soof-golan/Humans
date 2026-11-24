using Humans.Settings.Services;
using Microsoft.AspNetCore.Mvc;

namespace Humans.Settings.ViewComponents;

/// <summary>
/// The active event's name beside the brand, for signed-in members; nothing with no active event. Reads the
/// in-memory holder, never the database, because the layout renders it on every page.
/// </summary>
internal sealed class ActiveEventNameViewComponent(SectionSwitches activeEvent) : ViewComponent
{
    public async Task<IViewComponentResult> InvokeAsync()
    {
        if (User.Identity?.IsAuthenticated != true)
            return Content(string.Empty);

        var name = await activeEvent.GetActiveEventNameAsync(HttpContext.RequestAborted);

        // Named view: a lone string argument would be taken as the view name.
        return string.IsNullOrWhiteSpace(name) ? Content(string.Empty) : View("Default", name);
    }
}
