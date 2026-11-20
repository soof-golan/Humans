using System.Globalization;
using System.Text;
using Humans.AuditLog.Contracts;
using Humans.Base.Extensions;
using Humans.Base.Interfaces;
using Humans.Base.Localization;
using Humans.Settings.Contracts;
using Humans.Settings.Data;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Humans.Settings.Services;

/// <summary>Where a row on the Terminology tab comes from.</summary>
internal enum TerminologyRowSource
{
    /// <summary>The shipped file, untouched.</summary>
    File,

    /// <summary>The shipped file's entry, with a stored edit replacing its text.</summary>
    Edited,

    /// <summary>A stored edit the shipped file has no entry for.</summary>
    Added,

    /// <summary>The shipped file's entry, switched off by a stored edit.</summary>
    Removed,
}

/// <summary>
/// <paramref name="FileText"/> is what the shipped file says, when it has the entry; <paramref name="StockText"/> is
/// the resx text an override replaces, when the key exists.
/// </summary>
internal sealed record TerminologyRow(
    string Name, string Text, TerminologyRowSource Source, string? FileText = null, string? StockText = null);

internal sealed record TerminologyPreview(string Key, string Stock, string Now);

internal sealed record TerminologyLanguage(
    string Culture,
    IReadOnlyList<TerminologyRow> Terms,
    IReadOnlyList<TerminologyRow> Keys,
    IReadOnlyList<TerminologyPreview> Preview);

internal sealed record TerminologyEntryInput(string? Name, string? Text);

/// <summary>The deployment's terminology edits: stored in <c>system_settings</c>, in effect the moment they are saved.</summary>
internal interface ITerminologyEditService : IApplicationService
{
    /// <summary>The words in effect for <paramref name="culture"/>, each marked with where it comes from.</summary>
    TerminologyLanguage Describe(string culture);

    /// <summary>
    /// Takes the full lists as the tab shows them and stores only what differs from the shipped file: a changed or new
    /// row as an edit, a shipped row that is missing or has an empty text as a removal. Audited, naming
    /// <paramref name="actorUserId"/>, when something changed.
    /// </summary>
    /// <returns>An expected refusal naming the offending row.</returns>
    Task<EventSettingsSaveResult> SaveAsync(
        string culture, IReadOnlyList<TerminologyEntryInput> terms, IReadOnlyList<TerminologyEntryInput> keys,
        Guid actorUserId, CancellationToken cancellationToken = default);

    /// <summary>Drops every stored edit for <paramref name="culture"/>, leaving the shipped file's words.</summary>
    Task<EventSettingsSaveResult> ResetAsync(
        string culture, Guid actorUserId, CancellationToken cancellationToken = default);

    /// <summary>Puts the stored edits into effect. Startup only: every save does it for itself.</summary>
    Task LoadAsync(CancellationToken cancellationToken = default);
}

internal sealed class TerminologyEditor(
    ISettingsRepository repository,
    ITerminologyEdits terminology,
    IAuditLogService auditLog) : ITerminologyEditService
{
    internal const int MaxRows = 200;
    internal const int MaxWordLength = 300;
    internal const int MaxOverrideLength = 2000;

    // The stored value is capped at 1000 characters (system_settings.Value).
    private const int PartLength = 1000;

    /// <summary>What the tab's preview shows: the strings an editor is most likely changing words for.</summary>
    private static readonly string[] PreviewKeys =
    [
        "Nav_Shifts", "Nav_Events", "Camp_Plural", "Nav_Teams", "Home_ShiftsTitle", "Home_CampsTitle",
        "Shifts_BrowseTitle", "Camps_MyCamps_Title", "Events_BrowseTitle", "Governance_WhatIsAsociado",
        "Users_ProfileEdit_TierVolunteer",
    ];

    public TerminologyLanguage Describe(string culture)
    {
        var (shipped, edits) = (terminology.Shipped.For(culture), terminology.Edits.For(culture));
        return new TerminologyLanguage(
            culture,
            Rows(shipped.Terms, edits.Terms, StringComparer.OrdinalIgnoreCase, _ => null),
            Rows(shipped.Keys, edits.Keys, StringComparer.Ordinal, key => terminology.StockText(culture, key)),
            [.. PreviewKeys
                .Select(key => (Key: key, Stock: terminology.StockText(culture, key), Now: terminology.Text(culture, key)))
                .Where(p => p.Stock is not null && p.Now is not null)
                .Select(p => new TerminologyPreview(p.Key, p.Stock!, p.Now!))]);
    }

    public async Task<EventSettingsSaveResult> SaveAsync(
        string culture, IReadOnlyList<TerminologyEntryInput> terms, IReadOnlyList<TerminologyEntryInput> keys,
        Guid actorUserId, CancellationToken cancellationToken = default)
    {
        if (!culture.IsSupportedCultureCode())
            return new(false, "Unknown language.");

        var shipped = terminology.Shipped.For(culture);
        var termEdits = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var keyEdits = new Dictionary<string, string>(StringComparer.Ordinal);

        var refusal =
            Derive("Word", terms, shipped.Terms, termEdits, TerminologyWords.NormalizeTerm, ValidateWord)
            ?? Derive("Override", keys, shipped.Keys, keyEdits, key => key.Trim(),
                (key, text) => ValidateOverride(culture, key, text));
        if (refusal is not null)
            return new(false, refusal);

        return await StoreAsync(culture, new TerminologyEntries(termEdits, keyEdits), actorUserId, cancellationToken);
    }

    public Task<EventSettingsSaveResult> ResetAsync(
        string culture, Guid actorUserId, CancellationToken cancellationToken = default) =>
        culture.IsSupportedCultureCode()
            ? StoreAsync(culture, TerminologyEntries.Empty, actorUserId, cancellationToken)
            : Task.FromResult(new EventSettingsSaveResult(false, "Unknown language."));

    public async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        var count = await repository.GetValueAsync(SettingKeys.Terminology, cancellationToken);
        if (!int.TryParse(count, NumberStyles.None, CultureInfo.InvariantCulture, out var parts) || parts == 0)
            return;

        var json = new StringBuilder();
        for (var i = 0; i < parts; i++)
            json.Append(await repository.GetValueAsync(PartKey(i), cancellationToken));

        terminology.SetEdits(TerminologyWords.Parse(json.ToString()));
    }

    private async Task<EventSettingsSaveResult> StoreAsync(
        string culture, TerminologyEntries edits, Guid actorUserId, CancellationToken cancellationToken)
    {
        var before = terminology.Edits.For(culture);
        var (changedTerms, changedKeys) = (Changed(before.Terms, edits.Terms), Changed(before.Keys, edits.Keys));
        if (changedTerms + changedKeys == 0)
            return new(true);

        var all = terminology.Edits.With(culture, edits);
        var json = all.IsEmpty ? "" : all.ToJson();
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        var parts = 0;
        for (; parts * PartLength < json.Length; parts++)
            values[PartKey(parts)] = json.Substring(parts * PartLength, Math.Min(PartLength, json.Length - (parts * PartLength)));
        values[SettingKeys.Terminology] = parts.ToString(CultureInfo.InvariantCulture);

        await repository.SetValuesAsync(values, cancellationToken);
        terminology.SetEdits(all);
        await auditLog.LogAsync(
            SettingsAuditActions.EventSettingsUpdated, AuditEntityTypes.Terminology, Guid.Empty,
            $"Terminology {culture}: {changedTerms} words, {changedKeys} overrides changed.", actorUserId);

        return new(true);
    }

    /// <summary>Null, with <paramref name="edits"/> filled, or the refusal for the first bad row.</summary>
    private static string? Derive(
        string label,
        IReadOnlyList<TerminologyEntryInput> rows,
        IReadOnlyDictionary<string, string> shipped,
        Dictionary<string, string> edits,
        Func<string, string> normalize,
        Func<string, string, string?> validate)
    {
        var seen = new HashSet<string>(edits.Comparer);
        for (var i = 0; i < rows.Count; i++)
        {
            var name = normalize(rows[i].Name ?? "");
            var text = (rows[i].Text ?? "").ReplaceLineEndings("\n").Trim();
            if (name.Length == 0 && text.Length == 0)
                continue;

            var where = $"{label} row {i + 1}";
            if (name.Length == 0)
                return $"{where}: the left-hand field is empty.";
            if (!seen.Add(name))
                return $"{where}: \"{name}\" is listed twice.";
            if (seen.Count > MaxRows)
                return $"{label}s: at most {MaxRows} rows per language.";

            var fileText = shipped.GetValueOrDefault(name);
            if (text.Length == 0)
            {
                // Empty switches a shipped entry off; an empty row of the editor's own is simply not kept.
                if (fileText is not null)
                    edits[name] = "";
                continue;
            }

            // A row still saying what the shipped file says is not an edit, and the file was reviewed when it shipped.
            if (string.Equals(fileText, text, StringComparison.Ordinal))
                continue;

            if (validate(name, text) is { } problem)
                return $"{where} (\"{name}\"): {problem}";

            edits[name] = text;
        }

        foreach (var name in shipped.Keys.Where(name => !seen.Contains(name)))
            edits[name] = "";

        return null;
    }

    private static string? ValidateWord(string word, string replacement) =>
        Unsafe(word) ?? Unsafe(replacement)
        ?? (word.Contains('{', StringComparison.Ordinal) || word.Contains('}', StringComparison.Ordinal)
            || replacement.Contains('{', StringComparison.Ordinal) || replacement.Contains('}', StringComparison.Ordinal)
            ? "a word cannot contain { or }."
            : word.Length > MaxWordLength || replacement.Length > MaxWordLength
                ? $"at most {MaxWordLength} characters."
                : null);

    private string? ValidateOverride(string culture, string key, string text)
    {
        if (Unsafe(text) is { } unsafeText)
            return unsafeText;
        if (text.Length > MaxOverrideLength)
            return $"at most {MaxOverrideLength} characters.";
        if (terminology.StockText(culture, key) is not { } stock)
            return "no text has this key.";
        if (TerminologyWords.HasMarkup(stock))
            return "this text carries HTML markup and cannot be overridden; use word replacements for it.";

        var expected = TerminologyWords.Placeholders(stock);
        var rest = text;
        foreach (var placeholder in TerminologyWords.Placeholders(text))
            rest = rest.Replace(placeholder, "", StringComparison.Ordinal);
        if (!expected.SetEquals(TerminologyWords.Placeholders(text))
            || rest.Contains('{', StringComparison.Ordinal) || rest.Contains('}', StringComparison.Ordinal))
        {
            return expected.Count == 0
                ? "the original text has no placeholders, so { and } are not allowed."
                : $"it must keep exactly the placeholders of the original: {string.Join(" ", expected.Order(StringComparer.Ordinal))}";
        }

        return null;
    }

    // The words are encoded wherever they are emitted; refusing these as well means a slip there has nothing to act on.
    private static string? Unsafe(string text) =>
        text.Contains('<', StringComparison.Ordinal) || text.Contains('>', StringComparison.Ordinal)
            ? "< and > are not allowed."
            : text.Any(ch => char.IsControl(ch) && ch != '\n')
                ? "control characters are not allowed."
                : null;

    private static int Changed(IReadOnlyDictionary<string, string> before, IReadOnlyDictionary<string, string> after) =>
        before.Keys.Union(after.Keys, StringComparer.Ordinal).Count(name =>
            !string.Equals(before.GetValueOrDefault(name), after.GetValueOrDefault(name), StringComparison.Ordinal));

    private static List<TerminologyRow> Rows(
        IReadOnlyDictionary<string, string> shipped, IReadOnlyDictionary<string, string> edits,
        StringComparer comparer, Func<string, string?> stockText) =>
        [.. shipped.Keys.Union(edits.Keys, comparer).Order(StringComparer.OrdinalIgnoreCase).Select(name =>
        {
            var (fileText, edit) = (shipped.GetValueOrDefault(name), edits.GetValueOrDefault(name));
            var source = (fileText, edit) switch
            {
                (not null, null) => TerminologyRowSource.File,
                (not null, "") => TerminologyRowSource.Removed,
                (not null, _) => TerminologyRowSource.Edited,
                _ => TerminologyRowSource.Added,
            };
            return new TerminologyRow(name, edit ?? fileText ?? "", source, fileText, stockText(name));
        })];

    private static string PartKey(int index) =>
        string.Create(CultureInfo.InvariantCulture, $"{SettingKeys.Terminology}:{index}");
}

/// <summary>Reads the stored edits once at startup, as <see cref="ExternalLinks"/> does for the links.</summary>
internal sealed class TerminologyEditsLoader(IServiceScopeFactory scopeFactory, ILogger<TerminologyEditsLoader> logger)
    : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<ITerminologyEditService>().LoadAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Stock or shipped words are not worth refusing to start over.
            logger.LogWarning(ex, "Could not read the stored terminology edits; only the shipped words are in effect");
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
