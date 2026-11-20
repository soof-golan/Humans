using Humans.Base.Constants;
using Humans.Base.Extensions;
using Microsoft.AspNetCore.Mvc;

namespace Humans.Base.ViewComponents;

public class TempDataAlertsViewComponent : ViewComponent
{
    public IViewComponentResult Invoke()
    {
        // Flash messages are mostly literals in controllers and refusals from services, so the deployment's
        // terminology reaches them here, on the way out.
        var alerts = new List<TempDataAlert>();

        if (TempData[TempDataKeys.SuccessMessage] is string success)
            alerts.Add(new TempDataAlert("success", HttpContext.Terms(success)));

        if (TempData[TempDataKeys.ErrorMessage] is string error)
            alerts.Add(new TempDataAlert("danger", HttpContext.Terms(error)));

        if (TempData[TempDataKeys.InfoMessage] is string info)
            alerts.Add(new TempDataAlert("info", HttpContext.Terms(info)));

        return View(alerts);
    }

    public record TempDataAlert(string CssClass, string Message);
}
