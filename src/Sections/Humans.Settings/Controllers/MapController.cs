using Humans.Settings.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Humans.Settings.Controllers;

/// <summary>The active event's external map, embedded under the top nav. The view's model is its address.</summary>
[Authorize]
[Route("Map")]
internal sealed class MapController(SectionSwitches activeEvent) : Controller
{
    /// <summary>Set before the first bounce, so a browser passes through the map's sign-in once per session.</summary>
    internal const string SignInTriedCookie = "map-sso";

    /// <summary>What the map's sign-in appends to its return address; its own framed sign-in returns without it.</summary>
    internal const string ReturnedMarker = "sso";

    [HttpGet("")]
    public IActionResult Index()
    {
        if (activeEvent.MapEmbedUrl is not { } url)
            return NotFound();

        // A frame cannot take the visitor through the identity provider the two sites share, so the whole tab goes
        // once, before the frame loads, and comes back here whether or not it signed anyone in. The cookie is the
        // loop guard: it is set before leaving, so no answer from the other side can send the browser round again.
        if (activeEvent.MapSignInUrl is { } signIn
            && !Request.Query.ContainsKey(ReturnedMarker)
            && !Request.Cookies.ContainsKey(SignInTriedCookie))
        {
            Response.Cookies.Append(SignInTriedCookie, "1", new CookieOptions
            {
                HttpOnly = true,
                Secure = true,
                SameSite = SameSiteMode.Lax,
                IsEssential = true,
                Path = "/Map",
            });

            var returnTo = $"{Request.Scheme}://{Request.Host}{Request.PathBase}/Map?{ReturnedMarker}=1";
            var separator = signIn.Contains('?', StringComparison.Ordinal) ? '&' : '?';
            return Redirect($"{signIn}{separator}return_to={Uri.EscapeDataString(returnTo)}");
        }

        return View(model: url);
    }
}
