using Humans.Settings.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Humans.Settings.Controllers;

/// <summary>The top nav's Wiki entry: a nav item cannot carry an address an admin sets at runtime, so it lands here.</summary>
[Authorize]
[Route("Wiki")]
internal sealed class WikiController(ExternalLinks links) : Controller
{
    [HttpGet("")]
    public IActionResult Index() => links.WikiUrl is { } url ? Redirect(url) : NotFound();
}
