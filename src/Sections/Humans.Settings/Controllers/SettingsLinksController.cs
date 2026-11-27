using Humans.Base.Authorization;
using Humans.Base.Controllers;
using Humans.Settings.Services;
using Humans.Users.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Humans.Settings.Controllers;

/// <summary>
/// Kiez Burn fork: the external-link forms on the event tab (wiki, map, map sign-in, privacy policy). Beside
/// <see cref="SettingsAdminController"/> under the same <c>/Settings/Admin</c> prefix, so upstream edits to it
/// merge cleanly.
/// </summary>
[Authorize(Policy = PolicyNames.AdminOnly)]
[Route("Settings/Admin")]
internal sealed class SettingsLinksController(
    ISettingsWriteService settingsService,
    IUserService userService) : HumansControllerBase(userService)
{
    [HttpPost("Wiki")]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> Wiki(string? wikiUrl, CancellationToken ct = default) =>
        SaveAsync((actor, c) => settingsService.SaveWikiUrlAsync(wikiUrl, actor, c), "Wiki link saved.", ct);

    [HttpPost("Map")]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> Map(string? mapEmbedUrl, CancellationToken ct = default) =>
        SaveAsync((actor, c) => settingsService.SaveMapEmbedUrlAsync(mapEmbedUrl, actor, c), "Map address saved.", ct);

    [HttpPost("PrivacyPolicy")]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> PrivacyPolicy(string? privacyPolicyUrl, CancellationToken ct = default) =>
        SaveAsync((actor, c) => settingsService.SavePrivacyPolicyUrlAsync(privacyPolicyUrl, actor, c),
            "Privacy policy link saved.", ct);

    [HttpPost("MapSignIn")]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> MapSignIn(string? mapSignInUrl, CancellationToken ct = default) =>
        SaveAsync((actor, c) => settingsService.SaveMapSignInUrlAsync(mapSignInUrl, actor, c),
            "Map sign-in address saved.", ct);

    private async Task<IActionResult> SaveAsync(
        Func<Guid, CancellationToken, Task<EventSettingsSaveResult>> save, string saved, CancellationToken ct)
    {
        var actor = await GetCurrentUserInfoAsync(ct);
        if (actor is null) return Challenge();

        var result = await save(actor.Id, ct);
        if (result.Succeeded)
            SetSuccess(saved);
        else
            SetError(result.ErrorMessage!);
        return Redirect("/Settings#event");
    }
}
