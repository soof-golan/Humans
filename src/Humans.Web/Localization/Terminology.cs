using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Humans.Base.Interfaces;

namespace Humans.Web.Localization;

/// <summary>
/// A deployment's replacement vocabulary, read from <c>Terminology/{name}.json</c>: per culture, whole-word term
/// replacements and exact per-key overrides. See <c>docs/features/global/deployment-terminology.md</c>.
/// </summary>
internal sealed partial class Terminology : ITerminology
{
    internal const string ConfigurationKey = "Branding:Terminology";

    private readonly Dictionary<string, CultureTerms> _byCulture;
    private readonly ConcurrentDictionary<string, CultureTerms?> _resolved = new(StringComparer.Ordinal);

    private Terminology(Dictionary<string, CultureTerms> byCulture) => _byCulture = byCulture;

    /// <summary>Changes nothing.</summary>
    public static Terminology None { get; } = new(new Dictionary<string, CultureTerms>(StringComparer.Ordinal));

    public bool IsEmpty => _byCulture.Count == 0;

    public string Apply(string text) => For(CultureInfo.CurrentUICulture)?.Replace(text) ?? text;

    /// <summary>The entry for <paramref name="culture"/> or its nearest parent (<c>de-AT</c> uses <c>de</c>).</summary>
    internal CultureTerms? For(CultureInfo culture)
    {
        if (_byCulture.Count == 0)
        {
            return null;
        }

        return _resolved.GetOrAdd(
            culture.Name,
            static (_, state) =>
            {
                for (var c = state.culture; !string.IsNullOrEmpty(c.Name); c = c.Parent)
                {
                    if (state.byCulture.TryGetValue(c.Name, out var terms))
                    {
                        return terms;
                    }
                }

                return null;
            },
            (culture, byCulture: _byCulture));
    }

    /// <summary>
    /// Reads <c>{directory}/{name}.json</c>. A problem (unknown name, malformed file) yields <see cref="None"/> and a
    /// message for the startup log: wrong words are a nuisance, a site that will not start is an outage.
    /// </summary>
    internal static TerminologyLoad Load(string directory, string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return new(None, null);
        }

        if (!FileName().IsMatch(name))
        {
            return Fail(name, "the name may only hold lowercase letters, digits and hyphens");
        }

        var path = Path.Combine(directory, name + ".json");
        if (!File.Exists(path))
        {
            var shipped = Directory.Exists(directory)
                ? string.Join(", ", Directory.EnumerateFiles(directory, "*.json").Select(Path.GetFileNameWithoutExtension).Order(StringComparer.Ordinal))
                : "";
            return Fail(name, $"no such file in {directory} (shipped: {(shipped.Length == 0 ? "none" : shipped)})");
        }

        try
        {
            return new(Parse(File.ReadAllText(path)), null);
        }
        catch (Exception ex) when (ex is JsonException or FormatException or IOException)
        {
            return Fail(name, ex.Message);
        }
    }

    /// <summary>Throws <see cref="JsonException"/> or <see cref="FormatException"/> on text that is not a terminology.</summary>
    internal static Terminology Parse(string json)
    {
        using var document = JsonDocument.Parse(
            json, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });

        var byCulture = new Dictionary<string, CultureTerms>(StringComparer.Ordinal);
        foreach (var culture in Properties(document.RootElement, "the file"))
        {
            CultureInfo info;
            try
            {
                info = CultureInfo.GetCultureInfo(culture.Name, predefinedOnly: true);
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
                    var from = isTerms ? Whitespace().Replace(entry.Name.Trim(), " ") : entry.Name.Trim();
                    if (from.Length == 0
                        || entry.Value.ValueKind != JsonValueKind.String
                        || (isTerms && string.IsNullOrWhiteSpace(entry.Value.GetString())))
                    {
                        throw new FormatException(
                            $"\"{culture.Name}\".\"{part.Name}\".\"{entry.Name}\" must map a non-empty name to a string");
                    }

                    target[from] = entry.Value.GetString()!;
                }
            }

            byCulture[info.Name] = new CultureTerms(info, terms, keys);
        }

        return new Terminology(byCulture);
    }

    private static JsonElement.ObjectEnumerator Properties(JsonElement element, string what) =>
        element.ValueKind == JsonValueKind.Object
            ? element.EnumerateObject()
            : throw new FormatException($"{what} must be a JSON object");

    private static TerminologyLoad Fail(string name, string reason) =>
        new(None, $"{ConfigurationKey} = \"{name}\" is ignored and the stock words are used: {reason}.");

    [GeneratedRegex("^[a-z0-9-]{1,40}$", RegexOptions.None, 100)]
    private static partial Regex FileName();

    [GeneratedRegex(@"\s+", RegexOptions.None, 100)]
    private static partial Regex Whitespace();
}

/// <summary><see cref="Problem"/> says why the configured name was ignored; null when it loaded or none was set.</summary>
internal sealed record TerminologyLoad(Terminology Terminology, string? Problem);

/// <summary>One culture's replacements. Results are cached per string: the same resx values resolve every request.</summary>
internal sealed class CultureTerms
{
    // Spans a term must never be replaced inside: a format placeholder, an HTML tag (with its attributes) or entity,
    // a URL, an email address, a site-relative path.
    private const string Protected =
        @"\{[^{}]*\}|</?[A-Za-z][^<>]*>|&\#?\w+;|(?:https?://|www\.)[^\s<>""']+|[\w.+-]+@[\w-]+(?:\.[\w-]+)+|(?<![\w/.])/[\w\-.~/%?=&\#]+";

    private const int CacheLimit = 20_000;

    private readonly CultureInfo _culture;
    private readonly Dictionary<string, string> _terms;
    private readonly Dictionary<string, string> _keys = new(StringComparer.Ordinal);
    private readonly Dictionary<(string Set, string Key), string> _scopedKeys = [];
    private readonly Regex? _pattern;
    private readonly ConcurrentDictionary<string, string> _cache = new(StringComparer.Ordinal);

    internal CultureTerms(CultureInfo culture, Dictionary<string, string> terms, Dictionary<string, string> keys)
    {
        _culture = culture;
        _terms = terms;

        foreach (var (name, text) in keys)
        {
            var colon = name.IndexOf(':', StringComparison.Ordinal);
            if (colon < 0)
            {
                _keys[name] = text;
            }
            else
            {
                _scopedKeys[(name[..colon], name[(colon + 1)..])] = text;
            }
        }

        if (terms.Count > 0)
        {
            // Longest first, so "an asociado" wins over "asociado" at the same position.
            var alternatives = terms.Keys
                .OrderByDescending(t => t.Length)
                .ThenBy(t => t, StringComparer.Ordinal)
                .Select(t => string.Join(@"\s+", t.Split(' ').Select(Regex.Escape)));
            _pattern = new Regex(
                $@"(?<skip>{Protected})|(?<![\p{{L}}\p{{N}}_])(?<term>{string.Join('|', alternatives)})(?![\p{{L}}\p{{N}}_])",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture | RegexOptions.Compiled,
                TimeSpan.FromSeconds(1));
        }
    }

    /// <summary>The exact text configured for a resource key, <c>Set:Key</c> before a bare <c>Key</c>.</summary>
    internal string? Override(string resourceSet, string key) =>
        _scopedKeys.TryGetValue((resourceSet, key), out var scoped) ? scoped
        : _keys.TryGetValue(key, out var bare) ? bare
        : null;

    internal IEnumerable<string> OverrideKeys =>
        _keys.Keys.Concat(_scopedKeys.Keys.Select(k => $"{k.Set}:{k.Key}"));

    internal string Replace(string text)
    {
        if (_pattern is null || text.Length == 0)
        {
            return text;
        }

        if (_cache.TryGetValue(text, out var cached))
        {
            return cached;
        }

        var replaced = _pattern.Replace(text, Evaluate);
        // Resx values are a bounded set; the cap only guards against a caller feeding unbounded free text.
        if (_cache.Count < CacheLimit)
        {
            _cache[text] = replaced;
        }

        return replaced;
    }

    private string Evaluate(Match match)
    {
        var term = match.Groups["term"];
        if (!term.Success)
        {
            return match.Value;
        }

        var matched = term.Value;
        var normalized = matched.Any(char.IsWhiteSpace)
            ? string.Join(' ', matched.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            : matched;
        return _terms.TryGetValue(normalized, out var replacement) ? MatchCase(matched, replacement) : matched;
    }

    // VOLUNTEER -> CO-CREATOR, Volunteer -> Co-creator, volunteer -> the replacement as the file wrote it.
    private string MatchCase(string matched, string replacement)
    {
        var letters = 0;
        var allUpper = true;
        foreach (var ch in matched)
        {
            if (char.IsLetter(ch))
            {
                letters++;
                allUpper &= char.IsUpper(ch);
            }
        }

        if (letters > 1 && allUpper)
        {
            return replacement.ToUpper(_culture);
        }

        return char.IsUpper(matched[0]) && char.IsLower(replacement[0])
            ? char.ToUpper(replacement[0], _culture) + replacement[1..]
            : replacement;
    }
}
