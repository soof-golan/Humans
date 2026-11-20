using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using Humans.Base;
using Humans.Base.Interfaces;
using Humans.Base.Localization;
using Humans.Web.Extensions;
using Microsoft.Extensions.Localization;

namespace Humans.Web.Localization;

/// <summary>
/// The deployment's replacement vocabulary in effect: the shipped <c>Terminology/{name}.json</c> with the edits stored
/// in Settings layered on top. <see cref="SetEdits"/> swaps the whole matcher, caches included. See
/// <c>docs/features/global/deployment-terminology.md</c>.
/// </summary>
internal sealed partial class Terminology(TerminologyWords shipped, IStringLocalizerFactory? stock = null)
    : ITerminology, ITerminologyEdits
{
    internal const string ConfigurationKey = "Branding:Terminology";

    private readonly Lazy<IReadOnlyList<Type>> _resourceSets = new(
        () => [typeof(SharedResource), .. SectionDiscoveryExtensions.SectionResourceTypes()]);

    private volatile Snapshot _current = new(TerminologyWords.Empty, TerminologyWords.Layer(shipped, TerminologyWords.Empty));

    // Stock never changes, so these outlive every SetEdits.
    private readonly ConcurrentDictionary<string, CultureTerms> _stock = new(StringComparer.Ordinal);

    public TerminologyWords Shipped => shipped;

    public TerminologyWords Edits => _current.Edits;

    public bool IsEmpty => _current.ByCulture.Count == 0;

    /// <summary>
    /// The path map as written (shipped with the edits on top), unchecked. The same instance until the next
    /// <see cref="SetEdits"/>, which is how <c>DeploymentPaths</c> knows to rebuild.
    /// </summary>
    internal IReadOnlyDictionary<string, string> Paths => _current.Paths;

    public void SetEdits(TerminologyWords edits) =>
        _current = new Snapshot(edits, TerminologyWords.Layer(shipped, edits));

    public string Apply(string text) => Terms(CultureInfo.CurrentUICulture).ReplaceText(text);

    public string? StockText(string culture, string key) =>
        Find(culture, key) is { } found ? NamedTerms.Resolve(found.Stock.Value, CultureInfo.GetCultureInfo(culture)) : null;

    public string? Text(string culture, string key)
    {
        if (Find(culture, key) is not { } found)
            return null;

        var terms = Terms(CultureInfo.GetCultureInfo(culture));
        return terms.Override(found.Set, found.Stock.Name, found.Stock.Value, html: false)
            ?? terms.Replace(found.Stock.Value, html: false);
    }

    /// <summary>
    /// What every text in <paramref name="culture"/> passes through: the deployment's entry (<see cref="For"/>), or
    /// one with no words, which still gives a named term its stock form.
    /// </summary>
    internal CultureTerms Terms(CultureInfo culture) =>
        For(culture) ?? _stock.GetOrAdd(culture.Name, static (_, c) => new CultureTerms(c, TerminologyEntries.Empty), culture);

    /// <summary>The deployment's entry for <paramref name="culture"/> or its nearest parent (<c>de-AT</c> uses <c>de</c>).</summary>
    internal CultureTerms? For(CultureInfo culture)
    {
        var current = _current;
        if (current.ByCulture.Count == 0)
        {
            return null;
        }

        return current.Resolved.GetOrAdd(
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
            (culture, byCulture: current.ByCulture));
    }

    /// <summary>
    /// Reads <c>{directory}/{name}.json</c>. A problem (unknown name, malformed file) yields no words and a message
    /// for the startup log: wrong words are a nuisance, a site that will not start is an outage.
    /// </summary>
    internal static TerminologyLoad Load(string directory, string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return new(TerminologyWords.Empty, null);
        }

        if (!FileName().IsMatch(name))
        {
            return Fail(name, "the name may only hold lowercase letters, digits and hyphens");
        }

        var path = Path.Combine(directory, name + ".json");
        if (!File.Exists(path))
        {
            var files = Directory.Exists(directory)
                ? string.Join(", ", Directory.EnumerateFiles(directory, "*.json").Select(Path.GetFileNameWithoutExtension).Order(StringComparer.Ordinal))
                : "";
            return Fail(name, $"no such file in {directory} (shipped: {(files.Length == 0 ? "none" : files)})");
        }

        try
        {
            return new(TerminologyWords.Parse(File.ReadAllText(path)), null);
        }
        catch (Exception ex) when (ex is JsonException or FormatException or IOException)
        {
            return Fail(name, ex.Message);
        }
    }

    private (string Set, LocalizedString Stock)? Find(string culture, string key)
    {
        if (stock is null)
            return null;

        var colon = key.IndexOf(':', StringComparison.Ordinal);
        var bare = colon < 0 ? key : key[(colon + 1)..];
        var before = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
        try
        {
            foreach (var set in _resourceSets.Value)
            {
                if (colon >= 0 && !key.AsSpan(0, colon).SequenceEqual(set.Name))
                    continue;

                var found = stock.Create(set)[bare];
                if (!found.ResourceNotFound)
                    return (set.Name, found);
            }

            return null;
        }
        finally
        {
            CultureInfo.CurrentUICulture = before;
        }
    }

    private static TerminologyLoad Fail(string name, string reason) =>
        new(TerminologyWords.Empty, $"{ConfigurationKey} = \"{name}\" is ignored and the stock words are used: {reason}.");

    [GeneratedRegex("^[a-z0-9-]{1,40}$", RegexOptions.None, 100)]
    private static partial Regex FileName();

    private sealed class Snapshot(TerminologyWords edits, TerminologyWords effective)
    {
        public TerminologyWords Edits => edits;

        public IReadOnlyDictionary<string, string> Paths => effective.Paths;

        public Dictionary<string, CultureTerms> ByCulture { get; } = effective.Cultures.ToDictionary(
            c => c.Key, c => new CultureTerms(CultureInfo.GetCultureInfo(c.Key), c.Value), StringComparer.Ordinal);

        public ConcurrentDictionary<string, CultureTerms?> Resolved { get; } = new(StringComparer.Ordinal);
    }
}

/// <summary><see cref="Problem"/> says why the configured name was ignored; null when it loaded or none was set.</summary>
internal sealed record TerminologyLoad(TerminologyWords Words, string? Problem);

/// <summary>
/// One culture's replacements, in this order: an exact-key <see cref="Override"/> wins outright; otherwise the named
/// terms (<c>{term:guide-entry}</c>) are resolved, then the word rules run on the rest. A form a token produced is
/// never rewritten by a word rule.
/// </summary>
/// <remarks>
/// Resource texts are cached per string: the same resx values resolve every request, and they are a bounded set.
/// Any other text (<see cref="ReplaceText"/>: literals, but also flash messages, which never repeat) goes through a
/// small cache of its own that is emptied when full, so it can neither grow nor crowd the resource texts out.
/// </remarks>
internal sealed class CultureTerms
{
    // Spans a term must never be replaced inside: a format placeholder, an HTML tag (with its attributes) or entity,
    // a URL, an email address, a site-relative path.
    private const string Protected =
        @"\{[^{}]*\}|</?[A-Za-z][^<>]*>|&\#?\w+;|(?:https?://|www\.)[^\s<>""']+|[\w.+-]+@[\w-]+(?:\.[\w-]+)+|(?<![\w/.])/[\w\-.~/%?=&\#]+";

    private const int CacheLimit = 20_000;

    internal const int TextCacheLimit = 1_000;

    private readonly CultureInfo _culture;
    private readonly IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> _named;
    private readonly ConcurrentDictionary<string, string> _textCache = new(StringComparer.Ordinal);
    private readonly IReadOnlyDictionary<string, string> _terms;
    private readonly Dictionary<string, string> _keys = new(StringComparer.Ordinal);
    private readonly Dictionary<(string Set, string Key), string> _scopedKeys = [];
    private readonly Regex? _pattern;
    private readonly ConcurrentDictionary<string, string> _cache = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, string> _htmlCache = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<(string Set, string Key, bool Html), string?> _overrides = new();

    internal CultureTerms(CultureInfo culture, TerminologyEntries entries)
    {
        _culture = culture;
        _named = entries.Named;
        // A brace in a word would break the string.Format of every text the word lands in.
        _terms = entries.Terms
            .Select(t => (t.Key, Text: t.Value.Replace("{", "", StringComparison.Ordinal).Replace("}", "", StringComparison.Ordinal)))
            .Where(t => !string.IsNullOrWhiteSpace(t.Text))
            .ToDictionary(t => t.Key, t => t.Text, StringComparer.OrdinalIgnoreCase);

        foreach (var (name, text) in entries.Keys)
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

        if (_terms.Count > 0)
        {
            // Longest first, so "an asociado" wins over "asociado" at the same position.
            var alternatives = _terms.Keys
                .OrderByDescending(t => t.Length)
                .ThenBy(t => t, StringComparer.Ordinal)
                .Select(t => string.Join(@"\s+", t.Split(' ').Select(Regex.Escape)));
            _pattern = new Regex(
                $@"(?<skip>{Protected})|(?<![\p{{L}}\p{{N}}_])(?<term>{string.Join('|', alternatives)})(?![\p{{L}}\p{{N}}_])",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture | RegexOptions.Compiled,
                TimeSpan.FromSeconds(1));
        }
    }

    /// <summary>
    /// The text configured for a resource key (<c>Set:Key</c> before a bare <c>Key</c>), HTML-encoded when
    /// <paramref name="html"/>. Null when there is none, and when it must not be used: the stock text carries markup
    /// (an override would replace trusted markup with its own), or the override's braces would break the caller's
    /// <c>string.Format</c>.
    /// </summary>
    internal string? Override(string resourceSet, string key, string stock, bool html)
    {
        if (_keys.Count == 0 && _scopedKeys.Count == 0)
        {
            return null;
        }

        return _overrides.GetOrAdd((resourceSet, key, html), static (id, state) =>
        {
            var (self, stock) = state;
            var text = self._scopedKeys.TryGetValue((id.Set, id.Key), out var scoped) ? scoped
                : self._keys.TryGetValue(id.Key, out var bare) ? bare
                : null;
            if (text is null || TerminologyWords.HasMarkup(stock) || !KeepsFormat(text, stock))
            {
                return null;
            }

            return id.Html ? HtmlEncoder.Default.Encode(text) : text;
        }, (this, stock));
    }

    /// <summary>
    /// A resource text with its named terms resolved and the word rules applied. A form or a replacement is
    /// HTML-encoded when <paramref name="html"/> (the caller emits the text as HTML) and whenever the text itself
    /// carries markup, which means some caller will. Only for texts from a resource set: the result is cached for good.
    /// </summary>
    internal string Replace(string text, bool html)
    {
        if (Untouched(text))
        {
            return text;
        }

        var cache = html ? _htmlCache : _cache;
        if (cache.TryGetValue(text, out var cached))
        {
            return cached;
        }

        var replaced = Compute(text, html);
        if (cache.Count < CacheLimit)
        {
            cache[text] = replaced;
        }

        return replaced;
    }

    /// <summary>As <see cref="Replace"/> on the plain path, for text that is not a resource string.</summary>
    internal string ReplaceText(string text)
    {
        if (Untouched(text))
        {
            return text;
        }

        if (_textCache.TryGetValue(text, out var cached))
        {
            return cached;
        }

        var replaced = Compute(text, html: false);
        if (_textCache.Count >= TextCacheLimit)
        {
            _textCache.Clear();
        }

        _textCache[text] = replaced;
        return replaced;
    }

    internal int TextCacheCount => _textCache.Count;

    private bool Untouched(string text) => text.Length == 0 || (_pattern is null && !NamedTerms.HasToken(text));

    private string Compute(string text, bool html)
    {
        // Decided on the text as written: a form must not be able to turn a plain text into "markup".
        var encode = html || TerminologyWords.HasMarkup(text);
        List<(int Start, int End)>? forms = null;
        if (NamedTerms.HasToken(text))
        {
            forms = [];
            text = NamedTerms.Resolve(text, _culture, name => _named.GetValueOrDefault(name), encode, forms);
        }

        return _pattern is null
            ? text
            : _pattern.Replace(text, match => InAForm(forms, match) ? match.Value : Evaluate(match, encode));
    }

    private static bool InAForm(List<(int Start, int End)>? forms, Match match)
    {
        if (forms is null)
        {
            return false;
        }

        foreach (var (start, end) in forms)
        {
            if (match.Index < end && match.Index + match.Length > start)
            {
                return true;
            }
        }

        return false;
    }

    private static bool KeepsFormat(string text, string stock)
    {
        var allowed = TerminologyWords.Placeholders(stock);
        var rest = text;
        foreach (var placeholder in TerminologyWords.Placeholders(text))
        {
            if (!allowed.Contains(placeholder))
            {
                return false;
            }

            rest = rest.Replace(placeholder, "", StringComparison.Ordinal);
        }

        return !rest.Contains('{', StringComparison.Ordinal) && !rest.Contains('}', StringComparison.Ordinal);
    }

    private string Evaluate(Match match, bool encode)
    {
        var term = match.Groups["term"];
        if (!term.Success)
        {
            return match.Value;
        }

        var matched = term.Value;
        var normalized = matched.Any(char.IsWhiteSpace) ? TerminologyWords.NormalizeTerm(matched) : matched;
        if (!_terms.TryGetValue(normalized, out var replacement))
        {
            return matched;
        }

        var cased = MatchCase(matched, replacement);
        return encode ? HtmlEncoder.Default.Encode(cased) : cased;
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
