using System.Collections;
using System.Collections.Concurrent;
using System.Globalization;
using System.Resources;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.RegularExpressions;

namespace Humans.Base.Localization;

/// <summary>
/// Named terms: a text refers to a concept by name (<c>{term:guide-entry}</c>, <c>{term:guide-entry|other}</c>,
/// <c>{Term:…}</c> for a capital first letter) and gets the word form the deployment defines for it, or the stock
/// form from <see cref="TermsResource"/>. See <c>docs/features/global/deployment-terminology.md</c>.
/// </summary>
/// <remarks>
/// A token is not a <c>string.Format</c> item and would make one throw, so it is resolved on the unformatted text.
/// Every brace group that starts <c>{term:</c> is consumed, known or not: an unknown term renders as its name.
/// </remarks>
public static partial class NamedTerms
{
    /// <summary>The singular, and the form a token without one asks for.</summary>
    public const string One = "one";

    /// <summary>The plural.</summary>
    public const string Other = "other";

    private const string PluralSuffix = "-" + Other;

    private static readonly ResourceManager Resources = new(typeof(TermsResource));

    private static readonly ConcurrentDictionary<string, IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>> ByCulture =
        new(StringComparer.Ordinal);

    /// <summary>Every term the code knows: the ones the neutral stock set defines.</summary>
    public static IReadOnlyList<string> Names { get; } =
        [.. Stock(CultureInfo.InvariantCulture).Keys.Order(StringComparer.Ordinal)];

    /// <summary>A term or form name as a token and a terminology file may write it.</summary>
    public static bool IsName(string name) => Name().IsMatch(name);

    public static bool HasToken(string text) =>
        text.Contains("{term:", StringComparison.Ordinal) || text.Contains("{Term:", StringComparison.Ordinal);

    /// <summary>
    /// The stock forms in <paramref name="culture"/>, by term then form: the neutral set with each parent culture's
    /// and then the culture's own entries on top, so a language may carry forms the others do not.
    /// </summary>
    public static IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> Stock(CultureInfo culture) =>
        ByCulture.GetOrAdd(culture.Name, static (_, culture) =>
        {
            var chain = new Stack<CultureInfo>();
            for (var c = culture; ; c = c.Parent)
            {
                chain.Push(c);
                if (string.IsNullOrEmpty(c.Name))
                    break;
            }

            var terms = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
            foreach (var c in chain)
            {
                if (Resources.GetResourceSet(c, createIfNotExists: true, tryParents: false) is not { } set)
                    continue;

                foreach (DictionaryEntry entry in set)
                {
                    if (entry.Key is not string key || entry.Value is not string text)
                        continue;

                    var dot = key.LastIndexOf('.');
                    if (dot <= 0)
                        continue;

                    if (!terms.TryGetValue(key[..dot], out var forms))
                        terms[key[..dot]] = forms = new Dictionary<string, string>(StringComparer.Ordinal);
                    forms[key[(dot + 1)..]] = text;
                }
            }

            return terms.ToDictionary(t => t.Key, t => (IReadOnlyDictionary<string, string>)t.Value, StringComparer.Ordinal);
        }, culture);

    /// <summary>
    /// <paramref name="form"/> of a term, or the nearest one it has: a form named <c>…-other</c> falls back to
    /// <see cref="Other"/>, and everything falls back to <see cref="One"/>. Null when the term has neither.
    /// </summary>
    public static string? Form(IReadOnlyDictionary<string, string> forms, string form)
    {
        if (Text(forms, form) is { } exact)
            return exact;

        var plural = string.Equals(form, Other, StringComparison.Ordinal) || form.EndsWith(PluralSuffix, StringComparison.Ordinal);
        return (plural ? Text(forms, Other) : null) ?? Text(forms, One);
    }

    /// <summary>
    /// <paramref name="text"/> with every token replaced by its word form in <paramref name="culture"/>:
    /// <paramref name="defined"/>'s forms when it has the term, else the stock ones. A form from
    /// <paramref name="defined"/> is untrusted plain text and is HTML-encoded when <paramref name="encode"/>.
    /// <paramref name="spans"/> receives where each form landed.
    /// </summary>
    public static string Resolve(
        string text,
        CultureInfo culture,
        Func<string, IReadOnlyDictionary<string, string>?>? defined = null,
        bool encode = false,
        List<(int Start, int End)>? spans = null)
    {
        if (!HasToken(text))
            return text;

        var stock = Stock(culture);
        var result = new StringBuilder(text.Length + 16);
        var last = 0;
        foreach (Match token in Token().Matches(text))
        {
            result.Append(text, last, token.Index - last);
            last = token.Index + token.Length;

            var name = token.Groups["name"].Value.Trim();
            var form = token.Groups["form"].Success ? token.Groups["form"].Value.Trim() : One;
            var deployment = defined?.Invoke(name);
            var forms = deployment ?? stock.GetValueOrDefault(name);
            var word = (forms is null ? null : Form(forms, form)) ?? name;
            // A brace in a form would break the string.Format of every text the form lands in.
            word = word.Replace("{", "", StringComparison.Ordinal).Replace("}", "", StringComparison.Ordinal);
            if (word.Length > 0 && token.Value[1] == 'T' && char.IsLower(word[0]))
                word = char.ToUpper(word[0], culture) + word[1..];

            // A stock form ships with the code, like the text around it, and goes in as written: an encoder would
            // turn "événements" into character references and the stock page would no longer be the same bytes.
            var start = result.Length;
            result.Append(encode && deployment is not null ? HtmlEncoder.Default.Encode(word) : word);
            spans?.Add((start, result.Length));
        }

        return result.Append(text, last, text.Length - last).ToString();
    }

    /// <summary><paramref name="text"/> with its tokens resolved to the stock forms of the current UI culture.</summary>
    public static string Resolve(string text) =>
        string.IsNullOrEmpty(text) ? text : Resolve(text, CultureInfo.CurrentUICulture);

    private static string? Text(IReadOnlyDictionary<string, string> forms, string form) =>
        forms.TryGetValue(form, out var text) && !string.IsNullOrWhiteSpace(text) ? text : null;

    [GeneratedRegex(@"\{[Tt]erm:(?<name>[^{}|]*)(?:\|(?<form>[^{}]*))?\}", RegexOptions.ExplicitCapture | RegexOptions.CultureInvariant, 1000)]
    private static partial Regex Token();

    [GeneratedRegex("^[a-z][a-z0-9-]{0,39}$", RegexOptions.CultureInvariant, 100)]
    private static partial Regex Name();
}
