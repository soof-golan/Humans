using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Humans.Base.Localization;

/// <summary>
/// One culture's replacements. <see cref="Terms"/> are whole-word replacements, matched ignoring case;
/// <see cref="Keys"/> replace one resource string outright, by <c>Key</c> or <c>ResourceSet:Key</c>.
/// </summary>
public sealed record TerminologyEntries(
    IReadOnlyDictionary<string, string> Terms, IReadOnlyDictionary<string, string> Keys)
{
    public static TerminologyEntries Empty { get; } = new(
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase),
        new Dictionary<string, string>(StringComparer.Ordinal));
}

/// <summary>
/// A terminology word list, per culture: what a shipped <c>Terminology/{name}.json</c> holds and what the edits
/// stored in Settings hold, in the same JSON shape. See <c>docs/features/global/deployment-terminology.md</c>.
/// </summary>
public sealed partial class TerminologyWords
{
    private static readonly JsonSerializerOptions Compact = new();

    private TerminologyWords(IReadOnlyDictionary<string, TerminologyEntries> cultures) => Cultures = cultures;

    public static TerminologyWords Empty { get; } =
        new(new Dictionary<string, TerminologyEntries>(StringComparer.Ordinal));

    public IReadOnlyDictionary<string, TerminologyEntries> Cultures { get; }

    public bool IsEmpty => Cultures.Count == 0;

    public TerminologyEntries For(string culture) =>
        Cultures.TryGetValue(culture, out var entries) ? entries : TerminologyEntries.Empty;

    /// <summary>This list with <paramref name="culture"/>'s entries replaced; an entry-less culture is dropped.</summary>
    public TerminologyWords With(string culture, TerminologyEntries entries)
    {
        var cultures = new Dictionary<string, TerminologyEntries>(Cultures, StringComparer.Ordinal);
        if (entries.Terms.Count == 0 && entries.Keys.Count == 0)
            cultures.Remove(culture);
        else
            cultures[culture] = entries;
        return new TerminologyWords(cultures);
    }

    /// <summary>
    /// <paramref name="edits"/> over <paramref name="shipped"/>, per culture: an edit replaces the shipped entry of the
    /// same name, an edit with an empty replacement removes it, and everything else in both lists stays.
    /// </summary>
    public static TerminologyWords Layer(TerminologyWords shipped, TerminologyWords edits)
    {
        var cultures = new Dictionary<string, TerminologyEntries>(StringComparer.Ordinal);
        foreach (var culture in shipped.Cultures.Keys.Union(edits.Cultures.Keys, StringComparer.Ordinal))
        {
            var (below, above) = (shipped.For(culture), edits.For(culture));
            var terms = Overlay(below.Terms, above.Terms, StringComparer.OrdinalIgnoreCase);
            var keys = Overlay(below.Keys, above.Keys, StringComparer.Ordinal);
            if (terms.Count > 0 || keys.Count > 0)
                cultures[culture] = new TerminologyEntries(terms, keys);
        }

        return new TerminologyWords(cultures);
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
        foreach (var culture in Properties(document.RootElement, "the word list"))
        {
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
            foreach (var part in Properties(culture.Value, $"\"{culture.Name}\""))
            {
                var target = part.Name switch
                {
                    "terms" => terms,
                    "keys" => keys,
                    _ => throw new FormatException(
                        $"\"{culture.Name}\" has an unknown property \"{part.Name}\" (expected \"terms\" and/or \"keys\")")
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

            cultures[name] = new TerminologyEntries(terms, keys);
        }

        return new TerminologyWords(cultures);
    }

    /// <summary>The JSON <see cref="Parse"/> reads back, on one line and in plain ASCII.</summary>
    public string ToJson() =>
        JsonSerializer.Serialize(
            Cultures.OrderBy(c => c.Key, StringComparer.Ordinal).ToDictionary(
                c => c.Key,
                c => new Dictionary<string, SortedDictionary<string, string>>(StringComparer.Ordinal)
                {
                    ["terms"] = new(c.Value.Terms.ToDictionary(t => t.Key, t => t.Value, StringComparer.Ordinal), StringComparer.Ordinal),
                    ["keys"] = new(c.Value.Keys.ToDictionary(k => k.Key, k => k.Value, StringComparer.Ordinal), StringComparer.Ordinal),
                },
                StringComparer.Ordinal),
            Compact);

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
