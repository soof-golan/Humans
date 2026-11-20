using Humans.Base.Authorization;
using Humans.Base.Controllers;
using Humans.Base.Extensions;
using Humans.Settings.Services;
using Humans.Users.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Primitives;

namespace Humans.Settings.Controllers;

/// <summary>
/// The writes behind <c>/Settings#terminology</c>. No GET: each POST is post-redirect-get, a refusal travelling as a
/// flash that names the row.
/// </summary>
[Authorize(Policy = PolicyNames.BoardOrAdmin)]
[Route("Settings/Terminology")]
internal sealed class SettingsTerminologyController(
    ITerminologyEditService editor,
    IUserService userService) : HumansControllerBase(userService)
{
    [HttpPost("{culture}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Save(string culture, CancellationToken ct = default)
    {
        var actor = await GetCurrentUserInfoAsync(ct);
        if (actor is null) return Challenge();

        // Read as posted, not model-bound: the rows are parallel fields and must stay aligned when one is empty.
        var form = Request.Form;
        var result = await editor.SaveAsync(
            culture,
            Rows(form["termFrom"], form["termTo"]),
            Rows(form["keyName"], form["keyText"]),
            [.. form["namedTerm"].Zip(form["namedForm"], form["namedText"])
                .Select(field => new TerminologyNamedInput(field.First, field.Second, field.Third))],
            actor.Id, ct);

        return BackToTab(culture, result, "Terminology saved.");
    }

    [HttpPost("{culture}/Reset")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Reset(string culture, CancellationToken ct = default)
    {
        var actor = await GetCurrentUserInfoAsync(ct);
        if (actor is null) return Challenge();

        return BackToTab(culture, await editor.ResetAsync(culture, actor.Id, ct), "Edits removed.");
    }

    [HttpPost("Addresses")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveAddresses(CancellationToken ct = default)
    {
        var actor = await GetCurrentUserInfoAsync(ct);
        if (actor is null) return Challenge();

        var form = Request.Form;
        return BackToTab(
            "", await editor.SavePathsAsync(Rows(form["pathFrom"], form["pathTo"]), actor.Id, ct), "Addresses saved.");
    }

    [HttpPost("Addresses/Reset")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ResetAddresses(CancellationToken ct = default)
    {
        var actor = await GetCurrentUserInfoAsync(ct);
        if (actor is null) return Challenge();

        return BackToTab("", await editor.ResetPathsAsync(actor.Id, ct), "Address edits removed.");
    }

    private IActionResult BackToTab(string culture, EventSettingsSaveResult result, string success)
    {
        if (result.Succeeded)
            SetSuccess(success);
        else
            SetError(result.ErrorMessage!);

        return Redirect(culture.IsSupportedCultureCode() ? $"/Settings?lang={culture}#terminology" : "/Settings#terminology");
    }

    private static List<TerminologyEntryInput> Rows(StringValues names, StringValues texts) =>
        [.. names.Zip(texts, (name, text) => new TerminologyEntryInput(name, text))];
}
