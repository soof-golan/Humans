using Humans.Base.Controllers;
using Humans.Base.Extensions;
using Humans.Camps.Contracts;
using Humans.Events.Contracts;
using Humans.Events.Filters;
using Humans.Events.Models;
using Humans.Events.Services;
using Humans.Events.Services.Dtos;
using Humans.Users.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using NodaTime;
using static Humans.Events.Helpers.EventsLookupHelpers;

namespace Humans.Events.Controllers;

/// <summary>
/// The admin import: the camp bulk-upload CSV, each row naming its host camp, imported approved. Manage only, since an
/// import approves.
/// </summary>
[Authorize(Policy = EventsPolicies.Manage)]
[Route("Events/Import")]
[ServiceFilter(typeof(EventsFeatureFilter))]
[Humans.Base.Attributes.SectionPart(EventsParts.Submissions)]
internal sealed class EventsImportController(
    IEventManagement guide,
    ICampService camps,
    IClock clock,
    IUserService userService,
    IStringLocalizer<EventsResource> localizer,
    ILogger<EventsImportController> logger) : HumansControllerBase(userService)
{
    [HttpGet("")]
    public IActionResult Index() => View(new List<BulkRowError>());

    [HttpGet("Example")]
    public async Task<IActionResult> Example(CancellationToken ct)
    {
        var burn = await LoadBurnSettingsAsync(guide, await guide.GetGuideSettingsAsync(ct), ct);
        var campNames = (await LoadCampsByIdAsync(camps, burn?.Id, ct)).Values
            .Select(camp => ResolveCampName(camp, burn!.Id))
            .OfType<string>()
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var categories = await guide.GetActiveCategoriesAsync(ct);

        var bytes = EventBulkUploadTemplateBuilder.BuildAdminImportExample(
            campNames, categories, burn?.TimeZone, burn?.GateOpeningDate, clock, HttpContext.Terms);
        return File(bytes, "text/csv", "import-example.csv");
    }

    [HttpPost("")]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(1 * 1024 * 1024)]
    public async Task<IActionResult> Import(IFormFile? file, CancellationToken ct)
    {
        var actor = await GetCurrentUserInfoAsync(ct);
        if (actor is null) return Unauthorized();

        var burn = await LoadBurnSettingsAsync(guide, await guide.GetGuideSettingsAsync(ct), ct);
        if (burn is null)
        {
            SetError("Set up the guide settings before importing.");
            return RedirectToAction(nameof(Index));
        }

        if (file is null || file.Length == 0)
        {
            SetError(localizer["Events_UploadSelectCsv"].Value);
            return RedirectToAction(nameof(Index));
        }

        BulkCsvParseResult parsed;
        try
        {
            using var reader = new StreamReader(file.OpenReadStream(), System.Text.Encoding.UTF8);
            parsed = BulkEventCsvParser.Parse(await reader.ReadToEndAsync(ct));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Admin event import CSV parse failed for user {UserId}", actor.Id);
            SetError(localizer["Events_Upload_ParseFailed"].Value);
            return RedirectToAction(nameof(Index));
        }

        if (parsed.Errors.Count > 0)
        {
            var detail = string.Join(" ", parsed.Errors.Select(parseError => localizer[parseError.Key, parseError.Args].Value));
            SetError(localizer["Events_Upload_ParseErrorDetail", detail].Value);
            return RedirectToAction(nameof(Index));
        }

        if (parsed.Rows.Count == 0)
        {
            SetError(localizer["Events_UploadNoRows"].Value);
            return RedirectToAction(nameof(Index));
        }

        var result = await guide.AdminImportAsync(actor.Id, parsed.Rows, burn, ct);
        if (result.HasErrors)
        {
            return View(nameof(Index), result.Errors
                .Select(e => new BulkRowError { RowNumber = e.RowNumber, Title = e.Title, Errors = e.Errors.ToList() })
                .ToList());
        }

        logger.LogInformation("Admin import by user {UserId}: {Created} events created approved", actor.Id, result.CreatedCount);
        SetSuccess(HttpContext.Terms("{Term:guide-entry|other} imported and approved: ") + result.CreatedCount);
        return RedirectToAction(nameof(EventsDashboardController.Index), "EventsDashboard");
    }
}
