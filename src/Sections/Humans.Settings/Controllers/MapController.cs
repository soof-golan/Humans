using Humans.Settings.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Humans.Settings.Controllers;

/// <summary>The external map an admin set, embedded under the top nav. The view's model is its address.</summary>
[Authorize]
[Route("Map")]
internal sealed class MapController(ExternalLinks links) : Controller
{
    [HttpGet("")]
    public IActionResult Index() => links.MapEmbedUrl is { } url ? View(model: url) : NotFound();
}
