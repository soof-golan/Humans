using Humans.Base.Extensions;
using Humans.Settings.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;

namespace Humans.Settings.ViewComponents;

/// <summary>
/// The tab is gated by its <c>SettingsTab.Policy</c> (Board or Admin), so everyone who sees it may edit. English and
/// German start open, as does the language a save just redirected back to (<c>?lang=</c>).
/// </summary>
internal sealed class TerminologySettingsTabViewComponent(
    ITerminologyEditService editor,
    IConfiguration configuration) : ViewComponent
{
    private static readonly string[] OpenByDefault = ["en", "de"];

    public IViewComponentResult Invoke()
    {
        var selected = HttpContext.Request.Query["lang"].ToString();
        return View(new TerminologyTabViewModel(
            configuration["Branding:Terminology"],
            editor.DescribePaths(),
            [.. CultureCatalog.SupportedCultureCodes
                .OrderByDescending(code => OpenByDefault.Contains(code, StringComparer.Ordinal))
                .Select(code => new TerminologyTabLanguage(
                    editor.Describe(code),
                    code.ToDisplayLanguageName(),
                    Open: OpenByDefault.Contains(code, StringComparer.Ordinal)
                        || string.Equals(code, selected, StringComparison.Ordinal)))]));
    }
}

internal sealed record TerminologyTabLanguage(TerminologyLanguage Words, string DisplayName, bool Open);

/// <summary><see cref="ShippedFile"/> is the configured file name, null when the deployment ships none.</summary>
internal sealed record TerminologyTabViewModel(
    string? ShippedFile, IReadOnlyList<TerminologyRow> Paths, IReadOnlyList<TerminologyTabLanguage> Languages);
