using System.Globalization;
using AwesomeAssertions;
using Humans.Base.Extensions;
using Humans.Base.Localization;
using Xunit;

namespace Humans.Base.Tests.Localization;

public class NamedTermsTests
{
    private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en");
    private static readonly CultureInfo German = CultureInfo.GetCultureInfo("de");

    [HumansFact]
    public void AToken_BecomesTheStockFormOfTheCulture_CapitalisedWhenItAsks()
    {
        NamedTerms.Resolve("{term:guide-entry} / {term:guide-entry|other} / {Term:guide-entry} / {Term:guide-entry|other}", English)
            .Should().Be("event / events / Event / Events");
        NamedTerms.Resolve("{term:guide-entry|other} durchsuchen", German).Should().Be("Veranstaltungen durchsuchen");
        NamedTerms.Resolve("L’{term:guide-entry} {0}", CultureInfo.GetCultureInfo("fr")).Should().Be("L’événement {0}");
        // A region uses its language.
        NamedTerms.Resolve("{Term:guide-entry|other}", CultureInfo.GetCultureInfo("de-AT")).Should().Be("Veranstaltungen");
    }

    [HumansFact]
    public void ALanguageMayCarryAFormTheOthersDoNot_AndAnUnknownFormFallsBackToPluralOrSingular()
    {
        // German ships "short" forms; English does not, and neither does a deployment that gives two forms.
        NamedTerms.Resolve("{term:guide-entry|short} / {term:guide-entry|short-other}", German).Should().Be("Event / Events");
        NamedTerms.Resolve("{term:guide-entry|short} / {term:guide-entry|short-other}", English).Should().Be("event / events");

        var forms = new Dictionary<string, string>(StringComparer.Ordinal) { ["one"] = "Workshop", ["other"] = "Workshops" };
        NamedTerms.Form(forms, "short").Should().Be("Workshop");
        NamedTerms.Form(forms, "short-other").Should().Be("Workshops");
        NamedTerms.Form(forms, "dative-other").Should().Be("Workshops");
        NamedTerms.Form(forms, "genitive").Should().Be("Workshop");
        // A deployment's own forms are never mixed with the stock ones.
        NamedTerms.Resolve("{term:guide-entry|short-other}", German, _ => forms).Should().Be("Workshops");

        var singularOnly = new Dictionary<string, string>(StringComparer.Ordinal) { ["one"] = "Workshop", ["other"] = " " };
        NamedTerms.Form(singularOnly, "other").Should().Be("Workshop");
        NamedTerms.Form(new Dictionary<string, string>(StringComparer.Ordinal), "one").Should().BeNull();
    }

    [HumansTheory]
    [InlineData("{term:nope}", "nope")]
    [InlineData("{Term:nope|other} x", "Nope x")]
    [InlineData("a {term:} b", "a  b")]
    [InlineData("{term:guide-entry|}", "event")]
    [InlineData("{term: guide-entry | other }", "events")]
    [InlineData("{0} {term:guide-entry} {1:N2}", "{0} event {1:N2}")]
    public void AStrayOrUnknownToken_NeverThrows_AndNeverReachesStringFormatAsABraceGroup(string text, string expected)
    {
        var resolved = NamedTerms.Resolve(text, English);

        resolved.Should().Be(expected);
        NamedTerms.HasToken(resolved).Should().BeFalse();
        var format = () => string.Format(CultureInfo.InvariantCulture, resolved, "a", 1.5);
        format.Should().NotThrow();
    }

    [HumansFact]
    public void ADeploymentsFormIsPlainText_EncodedOnRequest_AndCannotCarryABrace()
    {
        const string payload = "\"><img src=x onerror=alert(1)>";
        var forms = new Dictionary<string, string>(StringComparer.Ordinal) { ["one"] = payload, ["other"] = "work{0}shops}" };

        NamedTerms.Resolve("Edit {term:guide-entry}", English, _ => forms).Should().Be("Edit " + payload);
        NamedTerms.Resolve("Edit {term:guide-entry}", English, _ => forms, encode: true)
            .Should().NotContain("<img").And.Contain("&lt;img src=x onerror=alert(1)&gt;");
        NamedTerms.Resolve("{term:guide-entry|other}", English, _ => forms).Should().Be("work0shops");

        // The stock form ships with the code and goes in as written, so a stock page is the same bytes.
        NamedTerms.Resolve("{term:guide-entry|other}", CultureInfo.GetCultureInfo("fr"), encode: true).Should().Be("événements");
    }

    [HumansFact]
    public void Resolve_ReportsWhereEachFormLanded()
    {
        var spans = new List<(int Start, int End)>();

        var text = NamedTerms.Resolve("No {term:guide-entry|other} or {term:guide-entry}.", English, spans: spans);

        text.Should().Be("No events or event.");
        spans.Select(s => text[s.Start..s.End]).Should().Equal("events", "event");
    }

    [HumansTheory]
    [MemberData(nameof(SupportedCultures.All), MemberType = typeof(SupportedCultures))]
    public void EveryTerm_HasASingularAndAPluralInEveryCulture(string culture)
    {
        NamedTerms.Names.Should().Contain("guide-entry");
        var stock = NamedTerms.Stock(CultureInfo.GetCultureInfo(culture));

        foreach (var name in NamedTerms.Names)
        {
            NamedTerms.IsName(name).Should().BeTrue();
            stock[name].Keys.Should().OnlyContain(form => NamedTerms.IsName(form));
            stock[name][NamedTerms.One].Should().NotBeNullOrWhiteSpace();
            stock[name][NamedTerms.Other].Should().NotBeNullOrWhiteSpace();
            if (!string.Equals(culture, CultureCatalog.DefaultCultureCode, StringComparison.Ordinal))
            {
                stock[name][NamedTerms.Other].Should().NotBe(
                    NamedTerms.Stock(CultureInfo.InvariantCulture)[name][NamedTerms.Other],
                    $"{culture} must translate {name}, not fall back to English");
            }
        }
    }
}
