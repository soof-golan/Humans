using AwesomeAssertions;
using Humans.Base.Localization;
using Xunit;

namespace Humans.Base.Tests.Localization;

public class TerminologyWordsTests
{
    private static readonly TerminologyWords Shipped = TerminologyWords.Parse("""
        {
          "en": { "terms": { "volunteer": "co-creator", "barrio": "Kiez" }, "keys": { "Nav_Shifts": "Co-create" } },
          "de": { "terms": { "Barrio": "Kiez" } }
        }
        """);

    [HumansFact]
    public void Layer_AnEditReplacesAddsOrRemoves_AndTheRestOfBothListsStays()
    {
        var edits = TerminologyWords.Parse("""
            {
              "en": { "terms": { "Volunteer": "maker", "barrio": "", "camp": "village" }, "keys": { "Nav_Shifts": "" } },
              "fr": { "terms": { "bénévole": "co-créateur" } }
            }
            """);

        var effective = TerminologyWords.Layer(Shipped, edits);

        effective.For("en").Terms.Should().BeEquivalentTo(
            new Dictionary<string, string>(StringComparer.Ordinal) { ["volunteer"] = "maker", ["camp"] = "village" });
        effective.For("en").Keys.Should().BeEmpty();
        effective.For("de").Terms.Should().BeEquivalentTo(new Dictionary<string, string>(StringComparer.Ordinal) { ["Barrio"] = "Kiez" });
        effective.For("fr").Terms.Should().ContainKey("bénévole");
        effective.For("nl").Should().BeSameAs(TerminologyEntries.Empty);
    }

    [HumansFact]
    public void Layer_OfNothing_IsEmpty_AndACultureWhoseEveryEntryIsRemovedDisappears()
    {
        TerminologyWords.Layer(TerminologyWords.Empty, TerminologyWords.Empty).IsEmpty.Should().BeTrue();
        TerminologyWords.Layer(Shipped, TerminologyWords.Parse("""{ "de": { "terms": { "barrio": "" } } }"""))
            .Cultures.Keys.Should().BeEquivalentTo("en");
    }

    [HumansFact]
    public void ToJson_ReadsBackTheSame_InPlainAscii()
    {
        var words = TerminologyWords.Parse("""
            { "de": { "terms": { "  an   asociado ": "ein \"Vereinsmitglied\" & Ko <ß>" }, "keys": { "Nav_Shifts": "" } } }
            """);

        var json = words.ToJson();
        var back = TerminologyWords.Parse(json);

        json.Should().MatchRegex("^[\\x20-\\x7e]+$").And.NotContain("<");
        back.For("de").Terms.Should().BeEquivalentTo(
            new Dictionary<string, string>(StringComparer.Ordinal) { ["an asociado"] = "ein \"Vereinsmitglied\" & Ko <ß>" });
        back.For("de").Keys.Should().BeEquivalentTo(new Dictionary<string, string>(StringComparer.Ordinal) { ["Nav_Shifts"] = "" });
    }

    [HumansFact]
    public void ANamedTermsFormsLayerAsOneEntry_AnEditReplacesTheSetWhole_AndAnEmptySetRemovesIt()
    {
        var shipped = TerminologyWords.Parse("""
            {
              "en": { "named": { "guide-entry": { "one": "workshop", "other": "workshops", "short": "ws" } } },
              "de": { "named": { "guide-entry": { "one": "Workshop", "other": "Workshops" } } }
            }
            """);
        var edits = TerminologyWords.Parse("""
            {
              "en": { "named": { "guide-entry": { "one": "session", "other": "sessions" } } },
              "de": { "named": { "guide-entry": {} } }
            }
            """);

        var effective = TerminologyWords.Layer(shipped, edits);

        effective.For("en").Named["guide-entry"].Should().BeEquivalentTo(
            new Dictionary<string, string>(StringComparer.Ordinal) { ["one"] = "session", ["other"] = "sessions" });
        effective.Cultures.Keys.Should().BeEquivalentTo("en");
        TerminologyWords.Layer(shipped, TerminologyWords.Empty).For("de").Named.Should().ContainKey("guide-entry");

        // The stored shape reads back the same, the removal included.
        var back = TerminologyWords.Parse(edits.ToJson());
        back.For("en").Named["guide-entry"].Should().BeEquivalentTo(edits.For("en").Named["guide-entry"]);
        back.For("de").Named["guide-entry"].Should().BeEmpty();
        back.For("de").IsEmpty.Should().BeFalse();
        edits.With("de", TerminologyEntries.Empty).Cultures.Keys.Should().BeEquivalentTo("en");
    }

    [HumansTheory]
    [InlineData("""{ "en": { "named": [] } }""")]
    [InlineData("""{ "en": { "named": { "Guide Entry": { "one": "workshop" } } } }""")]
    [InlineData("""{ "en": { "named": { "guide-entry": { "One!": "workshop" } } } }""")]
    [InlineData("""{ "en": { "named": { "guide-entry": { "one": 3 } } } }""")]
    [InlineData("""{ "en": { "named": { "guide-entry": "workshop" } } }""")]
    public void Parse_RefusesANamedBlockThatIsNotTermsOfForms(string json)
    {
        var parse = () => TerminologyWords.Parse(json);

        parse.Should().Throw<FormatException>();
    }

    [HumansFact]
    public void With_ReplacesOneCulture_AndDropsItWhenItHasNoEntries()
    {
        var changed = Shipped.With("de", TerminologyEntries.Empty);

        changed.Cultures.Keys.Should().BeEquivalentTo("en");
        Shipped.Cultures.Keys.Should().BeEquivalentTo("en", "de");
    }

    [HumansTheory]
    [InlineData("Welcome, {0}", false)]
    [InlineData("a & b, 3 > 2", false)]
    [InlineData("<strong>Sign in</strong>", true)]
    [InlineData("Fish &amp; chips", true)]
    [InlineData("caf&#233;", true)]
    public void HasMarkup_IsATagOrACharacterReference(string text, bool expected) =>
        TerminologyWords.HasMarkup(text).Should().Be(expected);

    [HumansFact]
    public void Placeholders_AreTheNumberedOnes() =>
        TerminologyWords.Placeholders("{0} of {1:d} {name} {0}").Should().BeEquivalentTo("{0}", "{1:d}");
}
