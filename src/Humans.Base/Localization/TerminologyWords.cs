using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Humans.Base.Localization;

/// <summary>
/// One culture's replacements. <see cref="Terms"/> are whole-word replacements, matched ignoring case;
/// <see cref="Keys"/> replace one resource string outright, by <c>Key</c> or <c>ResourceSet:Key</c>;
/// <see cref="Named"/> gives a named term (<see cref="NamedTerms"/>) its word forms, by term then form.
/// </summary>
public sealed record TerminologyEntries(
    IReadOnlyDictionary<string, string> Terms,
    IReadOnlyDictionary<string, string> Keys,
    IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> Named)
{
    private static readonly IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> NoNamed =
        new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.Ordinal);

    public TerminologyEntries(IReadOnlyDictionary<string, string> terms, IReadOnlyDictionary<string, string> keys)
        : this(terms, keys, NoNamed)
    {
    }

    public static TerminologyEntries Empty { get; } = new(
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase),
        new Dictionary<string, string>(StringComparer.Ordinal));

    public bool IsEmpty => Terms.Count == 0 && Keys.Count == 0 && Named.Count == 0;
}

/// <summary>
/// A terminology word list, per culture: what a shipped <c>Terminology/{name}.json</c> holds and what the edits
/// stored in Settings hold, in the same JSON shape. See <c>docs/features/global/deployment-terminology.md</c>.
/// </summary>
public sealed partial class TerminologyWords
{
    private static readonly JsonSerializerOptions Compact = new();

    private const string PathsProperty = "paths";

    private const string NamedProperty = "named";

    private static readonly IReadOnlyDictionary<string, string> NoPaths =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    private TerminologyWords(
        IReadOnlyDictionary<string, TerminologyEntries> cultures, IReadOnlyDictionary<string, string> paths)
    {
        Cultures = cultures;
        Paths = paths;
    }

    public static TerminologyWords Empty { get; } =
        new(new Dictionary<string, TerminologyEntries>(StringComparer.Ordinal), NoPaths);

    public IReadOnlyDictionary<string, TerminologyEntries> Cultures { get; }

    /// <summary>
    /// The first path segment of a section's addresses (<c>Shifts</c>) to the segment the deployment shows instead
    /// (<c>Co-create</c>). The same in every language; matched ignoring case.
    /// </summary>
    public IReadOnlyDictionary<string, string> Paths { get; }

    public bool IsEmpty => Cultures.Count == 0 && Paths.Count == 0;

    public TerminologyEntries For(string culture) =>
        Cultures.TryGetValue(culture, out var entries) ? entries : TerminologyEntries.Empty;

    /// <summary>This list with <paramref name="culture"/>'s entries replaced; an entry-less culture is dropped.</summary>
    public TerminologyWords With(string culture, TerminologyEntries entries)
    {
        var cultures = new Dictionary<string, TerminologyEntries>(Cultures, StringComparer.Ordinal);
        if (entries.IsEmpty)
            cultures.Remove(culture);
        else
            cultures[culture] = entries;
        return new TerminologyWords(cultures, Paths);
    }

    /// <summary>This list with its <see cref="Paths"/> replaced.</summary>
    public TerminologyWords WithPaths(IReadOnlyDictionary<string, string> paths) =>
        new(Cultures, new Dictionary<string, string>(paths, StringComparer.OrdinalIgnoreCase));

    /// <summary>
    /// <paramref name="edits"/> over <paramref name="shipped"/>, per culture: an edit replaces the shipped entry of the
    /// same name, an edit with an empty replacement removes it, and everything else in both lists stays. The paths
    /// layer the same way. A named term's forms are one entry: an edit replaces the shipped set whole, and an edit
    /// with no form removes it.
    /// </summary>
    public static TerminologyWords Layer(TerminologyWords shipped, TerminologyWords edits)
    {
        var cultures = new Dictionary<string, TerminologyEntries>(StringComparer.Ordinal);
        foreach (var culture in shipped.Cultures.Keys.Union(edits.Cultures.Keys, StringComparer.Ordinal))
        {
            var (below, above) = (shipped.For(culture), edits.For(culture));
            var terms = Overlay(below.Terms, above.Terms, StringComparer.OrdinalIgnoreCase);
            var keys = Overlay(below.Keys, above.Keys, StringComparer.Ordinal);
            var named = new Dictionary<string, IReadOnlyDictionary<string, string>>(below.Named, StringComparer.Ordinal);
            foreach (var (name, forms) in above.Named)
                named[name] = forms;
            foreach (var name in named.Where(t => t.Value.Values.All(string.IsNullOrWhiteSpace)).Select(t => t.Key).ToList())
                named.Remove(name);

            var entries = new TerminologyEntries(terms, keys, named);
            if (!entries.IsEmpty)
                cultures[culture] = entries;
        }

        return new TerminologyWords(cultures, Overlay(shipped.Paths, edits.Paths, StringComparer.OrdinalIgnoreCase));
    }

    /// <summary>The numbered format placeholders (<c>{0}</c>, <c>{1:d}</c>) in a resource string.</summary>
    public static IReadOnlySet<string> Placeholders(string text) =>
        Placeholder().Matches(text).Select(m => m.Value).ToHashSet(StringComparer.Ordinal);

    /// <summary>
    /// A tag or a character reference: the resource text is HTML, headed for an HTML sink. Words are spliced into
    /// such a text HTML-encoded, and it cannot be overridden.
    /// </summary>
    public static bool HasMarkup(string text) =>
        text.Contains('<', StringComparison.Ordinal) || Entity().IsMatch(text);

    /// <summary>Throws <see cref="JsonException"/> or <see cref="FormatException"/> on text that is not a word list.</summary>
    public static TerminologyWords Parse(string json)
    {
        using var document = JsonDocument.Parse(
            json, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });

        var cultures = new Dictionary<string, TerminologyEntries>(StringComparer.Ordinal);
        var paths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var culture in Properties(document.RootElement, "the word list"))
        {
            if (string.Equals(culture.Name, PathsProperty, StringComparison.Ordinal))
            {
                foreach (var entry in Properties(culture.Value, $"\"{PathsProperty}\""))
                {
                    if (entry.Name.Trim().Length == 0 || entry.Value.ValueKind != JsonValueKind.String)
                        throw new FormatException($"\"{PathsProperty}\".\"{entry.Name}\" must map a non-empty name to a string");

                    paths[entry.Name.Trim()] = entry.Value.GetString()!.Trim();
                }

                continue;
            }

            string name;
            try
            {
                name = CultureInfo.GetCultureInfo(culture.Name, predefinedOnly: true).Name;
            }
            catch (CultureNotFoundException ex)
            {
                throw new FormatException($"'{culture.Name}' is not a culture name (expected e.g. \"en\", \"de\")", ex);
            }

            var terms = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var keys = new Dictionary<string, string>(StringComparer.Ordinal);
            var named = new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.Ordinal);
            foreach (var part in Properties(culture.Value, $"\"{culture.Name}\""))
            {
                if (string.Equals(part.Name, NamedProperty, StringComparison.Ordinal))
                {
                    foreach (var term in Properties(part.Value, $"\"{culture.Name}\".\"{NamedProperty}\""))
                        named[term.Name.Trim()] = Forms(term, $"\"{culture.Name}\".\"{NamedProperty}\"");

                    continue;
                }

                var target = part.Name switch
                {
                    "terms" => terms,
                    "keys" => keys,
                    _ => throw new FormatException(
                        $"\"{culture.Name}\" has an unknown property \"{part.Name}\" (expected \"terms\", \"keys\" and/or \"{NamedProperty}\")")
                };

                var isTerms = ReferenceEquals(target, terms);
                foreach (var entry in Properties(part.Value, $"\"{culture.Name}\".\"{part.Name}\""))
                {
                    var from = isTerms ? NormalizeTerm(entry.Name) : entry.Name.Trim();
                    if (from.Length == 0 || entry.Value.ValueKind != JsonValueKind.String)
                    {
                        throw new FormatException(
                            $"\"{culture.Name}\".\"{part.Name}\".\"{entry.Name}\" must map a non-empty name to a string");
                    }

                    target[from] = entry.Value.GetString()!;
                }
            }

            cultures[name] = new TerminologyEntries(terms, keys, named);
        }

        return new TerminologyWords(cultures, paths);
    }

    private static Dictionary<string, string> Forms(JsonProperty term, string where)
    {
        if (!NamedTerms.IsName(term.Name.Trim()))
            throw new FormatException($"{where}.\"{term.Name}\" is not a term name (lowercase letters, digits and hyphens)");

        var forms = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var form in Properties(term.Value, $"{where}.\"{term.Name}\""))
        {
            if (!NamedTerms.IsName(form.Name.Trim()) || form.Value.ValueKind != JsonValueKind.String)
            {
                throw new FormatException(
                    $"{where}.\"{term.Name}\".\"{form.Name}\" must map a form name (\"{NamedTerms.One}\", \"{NamedTerms.Other}\") to a string");
            }

            forms[form.Name.Trim()] = form.Value.GetString()!;
        }

        return forms;
    }

    /// <summary>The JSON <see cref="Parse"/> reads back, on one line and in plain ASCII.</summary>
    public string ToJson()
    {
        var root = new Dictionary<string, object>(StringComparer.Ordinal);
        if (Paths.Count > 0)
            root[PathsProperty] = Sorted(Paths);

        foreach (var (culture, entries) in Cultures.OrderBy(c => c.Key, StringComparer.Ordinal))
        {
            var parts = new Dictionary<string, object>(StringComparer.Ordinal)
            {
                ["terms"] = Sorted(entries.Terms),
                ["keys"] = Sorted(entries.Keys),
            };
            if (entries.Named.Count > 0)
            {
                parts[NamedProperty] = new SortedDictionary<string, SortedDictionary<string, string>>(
                    entries.Named.ToDictionary(t => t.Key, t => Sorted(t.Value), StringComparer.Ordinal), StringComparer.Ordinal);
            }

            root[culture] = parts;
        }

        return JsonSerializer.Serialize(root, Compact);
    }

    private static SortedDictionary<string, string> Sorted(IReadOnlyDictionary<string, string> entries) =>
        new(entries.ToDictionary(e => e.Key, e => e.Value, StringComparer.Ordinal), StringComparer.Ordinal);

    /// <summary>A term as it is matched: trimmed, inner whitespace collapsed to single spaces.</summary>
    public static string NormalizeTerm(string term) => Whitespace().Replace(term.Trim(), " ");

    private static Dictionary<string, string> Overlay(
        IReadOnlyDictionary<string, string> below, IReadOnlyDictionary<string, string> above, StringComparer comparer)
    {
        var merged = new Dictionary<string, string>(below, comparer);
        foreach (var (name, text) in above)
            merged[name] = text;

        foreach (var name in merged.Where(e => string.IsNullOrWhiteSpace(e.Value)).Select(e => e.Key).ToList())
            merged.Remove(name);

        return merged;
    }

    private static JsonElement.ObjectEnumerator Properties(JsonElement element, string what) =>
        element.ValueKind == JsonValueKind.Object
            ? element.EnumerateObject()
            : throw new FormatException($"{what} must be a JSON object");

    [GeneratedRegex(@"\s+", RegexOptions.None, 100)]
    private static partial Regex Whitespace();

    [GeneratedRegex(@"&\#?\w+;", RegexOptions.NonBacktracking)]
    private static partial Regex Entity();

    [GeneratedRegex(@"\{\d+[^{}]*\}", RegexOptions.NonBacktracking)]
    private static partial Regex Placeholder();
}
