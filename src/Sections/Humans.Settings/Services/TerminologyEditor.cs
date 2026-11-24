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

    /// <summary>A named term neither the shipped file nor an edit defines: the stock word is in use.</summary>
    Stock,
}

/// <summary>
/// <paramref name="FileText"/> is what the shipped file says, when it has the entry; <paramref name="StockText"/> is
/// the resx text an override replaces, when the key exists.
/// </summary>
internal sealed record TerminologyRow(
    string Name, string Text, TerminologyRowSource Source, string? FileText = null, string? StockText = null);

internal sealed record TerminologyPreview(string Key, string Stock, string Now);

/// <summary>
/// One form of a named term: <paramref name="Text"/> is the deployment's word (empty when it defines none),
/// <paramref name="StockText"/> the word in use without one.
/// </summary>
internal sealed record TerminologyNamedForm(string Form, string Text, string? StockText, string? FileText = null);

/// <summary>A named term the code knows (<see cref="NamedTerms.Names"/>), with every form it can be given.</summary>
internal sealed record TerminologyNamedTerm(
    string Name, TerminologyRowSource Source, IReadOnlyList<TerminologyNamedForm> Forms)
{
    /// <summary>The term as a row, for the source badge the words and overrides use.</summary>
    public TerminologyRow Badge => new(
        Name, "", Source,
        Forms.Any(f => f.FileText is not null) ? string.Join(" / ", Forms.Where(f => f.FileText is not null).Select(f => f.FileText)) : null);
}

internal sealed record TerminologyLanguage(
    string Culture,
    IReadOnlyList<TerminologyRow> Terms,
    IReadOnlyList<TerminologyRow> Keys,
    IReadOnlyList<TerminologyPreview> Preview)
{
    public IReadOnlyList<TerminologyNamedTerm> Named { get; init; } = [];
}

internal sealed record TerminologyEntryInput(string? Name, string? Text);

/// <summary>One form field of the tab's named-terms block.</summary>
internal sealed record TerminologyNamedInput(string? Term, string? Form, string? Text);

/// <summary>The deployment's terminology edits: stored in <c>system_settings</c>, in effect the moment they are saved.</summary>
internal interface ITerminologyEditService : IApplicationService
{
    /// <summary>The words in effect for <paramref name="culture"/>, each marked with where it comes from.</summary>
    TerminologyLanguage Describe(string culture);

    /// <summary>
    /// Takes the full lists as the tab shows them and stores only what differs from the shipped file: a changed or new
    /// row as an edit, a shipped row that is missing or has an empty text as a removal. A named term in
    /// <paramref name="named"/> is stored when its forms differ from the shipped ones, and as a removal when every
    /// form is empty; a term that is not posted keeps its stored edit. Audited, naming
    /// <paramref name="actorUserId"/>, when something changed.
    /// </summary>
    /// <returns>An expected refusal naming the offending row.</returns>
    Task<EventSettingsSaveResult> SaveAsync(
        string culture, IReadOnlyList<TerminologyEntryInput> terms, IReadOnlyList<TerminologyEntryInput> keys,
        IReadOnlyList<TerminologyNamedInput> named, Guid actorUserId, CancellationToken cancellationToken = default);

    /// <summary>Drops every stored edit for <paramref name="culture"/>, leaving the shipped file's words.</summary>
    Task<EventSettingsSaveResult> ResetAsync(
        string culture, Guid actorUserId, CancellationToken cancellationToken = default);

    /// <summary>Puts the stored edits into effect. Startup only: every save does it for itself.</summary>
    Task LoadAsync(CancellationToken cancellationToken = default);

    /// <summary>The address map in effect (first path segment to the deployment's), each row marked like a word.</summary>
    IReadOnlyList<TerminologyRow> DescribePaths();

    /// <summary>
    /// As <see cref="SaveAsync"/>, for the address map. Refused whole when any entry of the resulting map breaks a
    /// rule (<see cref="Humans.Base.Hosting.IDeploymentPaths.Problems"/>): a bad map breaks navigation.
    /// </summary>
    Task<EventSettingsSaveResult> SavePathsAsync(
        IReadOnlyList<TerminologyEntryInput> paths, Guid actorUserId, CancellationToken cancellationToken = default);

    /// <summary>Drops every stored address edit, leaving the shipped file's map.</summary>
    Task<EventSettingsSaveResult> ResetPathsAsync(Guid actorUserId, CancellationToken cancellationToken = default);
}

internal sealed class TerminologyEditor(
    ISettingsRepository repository,
    ITerminologyEdits terminology,
    Humans.Base.Hosting.IDeploymentPaths deploymentPaths,
    IAuditLogService auditLog) : ITerminologyEditService
{
    internal const int MaxRows = 200;
    internal const int MaxPaths = 50;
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
                .Select(p => new TerminologyPreview(p.Key, p.Stock!, p.Now!))])
        {
            Named = [.. NamedTerms.Names.Select(name => Named(culture, name, shipped.Named, edits.Named))],
        };
    }

    public async Task<EventSettingsSaveResult> SaveAsync(
        string culture, IReadOnlyList<TerminologyEntryInput> terms, IReadOnlyList<TerminologyEntryInput> keys,
        IReadOnlyList<TerminologyNamedInput> named, Guid actorUserId, CancellationToken cancellationToken = default)
    {
        if (!culture.IsSupportedCultureCode())
            return new(false, "Unknown language.");

        var shipped = terminology.Shipped.For(culture);
        var termEdits = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var keyEdits = new Dictionary<string, string>(StringComparer.Ordinal);
        var namedEdits = new Dictionary<string, IReadOnlyDictionary<string, string>>(
            terminology.Edits.For(culture).Named, StringComparer.Ordinal);

        var refusal =
            Derive("Word", terms, shipped.Terms, termEdits, TerminologyWords.NormalizeTerm, ValidateWord)
            ?? Derive("Override", keys, shipped.Keys, keyEdits, key => key.Trim(),
                (key, text) => ValidateOverride(culture, key, text))
            ?? DeriveNamed(named, shipped.Named, namedEdits);
        if (refusal is not null)
            return new(false, refusal);

        return await StoreAsync(
            culture, new TerminologyEntries(termEdits, keyEdits, namedEdits), actorUserId, cancellationToken);
    }

    public Task<EventSettingsSaveResult> ResetAsync(
        string culture, Guid actorUserId, CancellationToken cancellationToken = default) =>
        culture.IsSupportedCultureCode()
            ? StoreAsync(culture, TerminologyEntries.Empty, actorUserId, cancellationToken)
            : Task.FromResult(new EventSettingsSaveResult(false, "Unknown language."));

    public IReadOnlyList<TerminologyRow> DescribePaths() =>
        Rows(terminology.Shipped.Paths, terminology.Edits.Paths, StringComparer.OrdinalIgnoreCase, _ => null);

    public async Task<EventSettingsSaveResult> SavePathsAsync(
        IReadOnlyList<TerminologyEntryInput> paths, Guid actorUserId, CancellationToken cancellationToken = default)
    {
        var edits = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (Derive("Address", paths, terminology.Shipped.Paths, edits, segment => segment.Trim().Trim('/'),
                (_, _) => null, MaxPaths, segment => segment.Trim().Trim('/')) is { } refusal)
        {
            return new(false, refusal);
        }

        // Checked as the map it would become, shipped entries included: the rules are about the whole map.
        var all = terminology.Edits.WithPaths(edits);
        var problems = deploymentPaths.Problems(TerminologyWords.Layer(terminology.Shipped, all).Paths);
        if (problems.Count > 0)
            return new(false, "Addresses: " + string.Join(" ", problems));

        return await StorePathsAsync(all, actorUserId, cancellationToken);
    }

    public Task<EventSettingsSaveResult> ResetPathsAsync(Guid actorUserId, CancellationToken cancellationToken = default) =>
        StorePathsAsync(
            terminology.Edits.WithPaths(new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)),
            actorUserId, cancellationToken);

    private async Task<EventSettingsSaveResult> StorePathsAsync(
        TerminologyWords all, Guid actorUserId, CancellationToken cancellationToken)
    {
        var changed = Changed(terminology.Edits.Paths, all.Paths);
        if (changed == 0)
            return new(true);

        await PersistAsync(all, $"Terminology addresses: {changed} changed.", actorUserId, cancellationToken);
        return new(true);
    }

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
        var changedNamed = before.Named.Keys.Union(edits.Named.Keys, StringComparer.Ordinal).Count(name =>
            !SameForms(before.Named.GetValueOrDefault(name), edits.Named.GetValueOrDefault(name)));
        if (changedTerms + changedKeys + changedNamed == 0)
            return new(true);

        var named = changedNamed == 0 ? "" : $", {changedNamed} named terms";
        await PersistAsync(
            terminology.Edits.With(culture, edits),
            $"Terminology {culture}: {changedTerms} words, {changedKeys} overrides{named} changed.", actorUserId, cancellationToken);
        return new(true);
    }

    private static TerminologyNamedTerm Named(
        string culture, string name,
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> shipped,
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> edits)
    {
        var (file, edit) = (shipped.GetValueOrDefault(name), edits.GetValueOrDefault(name));
        var removed = edit is not null && edit.Values.All(string.IsNullOrWhiteSpace);
        var source = (file, edit) switch
        {
            (null, null) => TerminologyRowSource.Stock,
            (not null, null) => TerminologyRowSource.File,
            (null, _) => removed ? TerminologyRowSource.Stock : TerminologyRowSource.Added,
            _ => removed ? TerminologyRowSource.Removed : TerminologyRowSource.Edited,
        };
        var inEffect = removed ? null : edit ?? file;
        var stock = NamedTerms.Stock(CultureInfo.GetCultureInfo(culture)).GetValueOrDefault(name)
            ?? new Dictionary<string, string>(StringComparer.Ordinal);

        string[] forms =
        [
            NamedTerms.One, NamedTerms.Other,
            .. stock.Keys.Concat(file?.Keys ?? []).Concat(edit?.Keys ?? [])
                .Where(form => form is not (NamedTerms.One or NamedTerms.Other))
                .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal),
        ];
        return new TerminologyNamedTerm(name, source, [.. forms.Select(form => new TerminologyNamedForm(
            form, inEffect?.GetValueOrDefault(form) ?? "", NamedTerms.Form(stock, form), file?.GetValueOrDefault(form)))]);
    }

    /// <summary>Null, with <paramref name="edits"/> brought up to date for every term posted, or the refusal.</summary>
    private static string? DeriveNamed(
        IReadOnlyList<TerminologyNamedInput> rows,
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> shipped,
        Dictionary<string, IReadOnlyDictionary<string, string>> edits)
    {
        foreach (var term in rows.GroupBy(row => (row.Term ?? "").Trim(), StringComparer.Ordinal))
        {
            var where = $"Named term \"{term.Key}\"";
            if (!NamedTerms.Names.Contains(term.Key, StringComparer.Ordinal))
                return $"{where}: there is no such term.";

            var forms = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var row in term)
            {
                var form = (row.Form ?? "").Trim();
                var text = (row.Text ?? "").Trim();
                if (text.Length == 0)
                    continue;
                if (!NamedTerms.IsName(form))
                    return $"{where}: \"{form}\" is not a form name.";
                if (!forms.TryAdd(form, text))
                    return $"{where}: the form \"{form}\" is listed twice.";
            }

            var file = shipped.GetValueOrDefault(term.Key);
            if (forms.Count == 0)
            {
                // Empty switches a shipped term off; with nothing shipped it is simply the stock word again.
                if (file is not null)
                    edits[term.Key] = forms;
                else
                    edits.Remove(term.Key);
                continue;
            }

            // Still what the shipped file says is not an edit, and the file was reviewed when it shipped.
            if (SameForms(file, forms))
            {
                edits.Remove(term.Key);
                continue;
            }

            if (!forms.ContainsKey(NamedTerms.One))
                return $"{where}: the singular is required when any form is filled in.";
            foreach (var (form, text) in forms)
            {
                if (ValidateWord(form, text) is { } problem)
                    return $"{where}, form \"{form}\": {problem}";
            }

            edits[term.Key] = forms;
        }

        return null;
    }

    private static bool SameForms(IReadOnlyDictionary<string, string>? a, IReadOnlyDictionary<string, string>? b) =>
        a is null || b is null
            ? ReferenceEquals(a, b)
            : a.Count == b.Count && a.All(form => string.Equals(b.GetValueOrDefault(form.Key), form.Value, StringComparison.Ordinal));

    private async Task PersistAsync(
        TerminologyWords all, string description, Guid actorUserId, CancellationToken cancellationToken)
    {
        var json = all.IsEmpty ? "" : all.ToJson();
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        var parts = 0;
        for (; parts * PartLength < json.Length; parts++)
            values[PartKey(parts)] = json.Substring(parts * PartLength, Math.Min(PartLength, json.Length - (parts * PartLength)));
        values[SettingKeys.Terminology] = parts.ToString(CultureInfo.InvariantCulture);

        await repository.SetValuesAsync(values, cancellationToken);
        terminology.SetEdits(all);
        await auditLog.LogAsync(
            SettingsAuditActions.EventSettingsUpdated, AuditEntityTypes.Terminology, Guid.Empty, description, actorUserId);
    }

    /// <summary>Null, with <paramref name="edits"/> filled, or the refusal for the first bad row.</summary>
    private static string? Derive(
        string label,
        IReadOnlyList<TerminologyEntryInput> rows,
        IReadOnlyDictionary<string, string> shipped,
        Dictionary<string, string> edits,
        Func<string, string> normalize,
        Func<string, string, string?> validate,
        int maxRows = MaxRows,
        Func<string, string>? normalizeText = null)
    {
        var seen = new HashSet<string>(edits.Comparer);
        for (var i = 0; i < rows.Count; i++)
        {
            var name = normalize(rows[i].Name ?? "");
            var text = (rows[i].Text ?? "").ReplaceLineEndings("\n").Trim();
            text = normalizeText?.Invoke(text) ?? text;
            if (name.Length == 0 && text.Length == 0)
                continue;

            var where = $"{label} row {i + 1}";
            if (name.Length == 0)
                return $"{where}: the left-hand field is empty.";
            if (!seen.Add(name))
                return $"{where}: \"{name}\" is listed twice.";
            if (seen.Count > maxRows)
                return $"{label}s: at most {maxRows} rows.";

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
