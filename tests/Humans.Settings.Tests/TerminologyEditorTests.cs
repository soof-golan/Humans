using AwesomeAssertions;
using Humans.AuditLog.Contracts;
using Humans.Base.Interfaces;
using Humans.Base.Localization;
using Humans.Settings.Contracts;
using Humans.Settings.Data;
using Humans.Settings.Services;
using NSubstitute;
using TestContext = Xunit.TestContext;

namespace Humans.Settings.Tests;

/// <summary>
/// The tab posts the whole list it showed; the service keeps only what differs from the shipped file, refuses what
/// could break or deface a page, and puts a save into effect before it returns.
/// </summary>
public sealed class TerminologyEditorTests
{
    private const string Payload = "\"><img src=x onerror=alert(1)>";
    private static readonly Guid Actor = Guid.NewGuid();

    private static readonly TerminologyWords Shipped = TerminologyWords.Parse("""
        {
          "paths": { "Events": "Workshops" },
          "en": { "terms": { "volunteer": "co-creator", "barrio": "Kiez" }, "keys": { "Nav_Shifts": "Co-create" } }
        }
        """);

    private readonly Humans.Base.Hosting.IDeploymentPaths _paths = Substitute.For<Humans.Base.Hosting.IDeploymentPaths>();

    private readonly Dictionary<string, string> _stored = new(StringComparer.Ordinal);
    private readonly ISettingsRepository _repository = Substitute.For<ISettingsRepository>();
    private readonly IAuditLogService _auditLog = Substitute.For<IAuditLogService>();
    private readonly FakeTerminology _terminology = new(Shipped);

    public TerminologyEditorTests()
    {
        _repository.GetValueAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(call => _stored.GetValueOrDefault(call.Arg<string>()));
        _repository.SetValuesAsync(Arg.Any<IReadOnlyDictionary<string, string>>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                foreach (var (key, value) in call.Arg<IReadOnlyDictionary<string, string>>())
                    _stored[key] = value;
                return Task.CompletedTask;
            });
    }

    private TerminologyEditor Sut(FakeTerminology? terminology = null) =>
        new(_repository, terminology ?? _terminology, _paths, _auditLog);

    [HumansFact]
    public async Task SavePathsAsync_KeepsOnlyWhatDiffersFromTheShippedMap_ChecksTheWholeMap_AndAuditsIt()
    {
        IReadOnlyDictionary<string, string>? checkedMap = null;
        _paths.Problems(Arg.Do<IReadOnlyDictionary<string, string>>(map => checkedMap = map)).Returns([]);

        var result = await Sut().SavePathsAsync(
            Rows(("Events", "Workshops"), (" /Shifts/ ", "/Co-create"), ("", "")), Actor, TestContext.Current.CancellationToken);

        result.Succeeded.Should().BeTrue();
        _terminology.Edits.Paths.Should().BeEquivalentTo(
            new Dictionary<string, string>(StringComparer.Ordinal) { ["Shifts"] = "Co-create" });
        checkedMap.Should().BeEquivalentTo(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Events"] = "Workshops", ["Shifts"] = "Co-create",
        });
        Sut().DescribePaths().Should().BeEquivalentTo(new[]
        {
            new TerminologyRow("Events", "Workshops", TerminologyRowSource.File, "Workshops"),
            new TerminologyRow("Shifts", "Co-create", TerminologyRowSource.Added),
        });
        await _auditLog.Received(1).LogAsync(
            SettingsAuditActions.EventSettingsUpdated, AuditEntityTypes.Terminology, Guid.Empty,
            "Terminology addresses: 1 changed.", Actor);

        var afterRestart = new FakeTerminology(Shipped);
        await Sut(afterRestart).LoadAsync(TestContext.Current.CancellationToken);
        afterRestart.Edits.Paths.Should().BeEquivalentTo(_terminology.Edits.Paths);
    }

    [HumansFact]
    public async Task SavePathsAsync_IsRefusedWhole_WhenAnyEntryOfTheMapBreaksARule()
    {
        _paths.Problems(Arg.Any<IReadOnlyDictionary<string, string>>())
            .Returns(["/Settings → /Gone: /Settings cannot be renamed."]);

        var result = await Sut().SavePathsAsync(
            Rows(("Events", "Workshops"), ("Shifts", "Co-create"), ("Settings", "Gone")), Actor,
            TestContext.Current.CancellationToken);

        await AssertRefusedAsync(result, "Addresses", "/Settings cannot be renamed");
    }

    [HumansFact]
    public async Task ResetPathsAsync_AndRemovingAShippedRow_ChangeOnlyTheAddresses()
    {
        var ct = TestContext.Current.CancellationToken;
        _paths.Problems(Arg.Any<IReadOnlyDictionary<string, string>>()).Returns([]);
        await Sut().SaveAsync("en", [.. ShippedTerms, new("camp", "village")], ShippedKeys, [], Actor, ct);

        // The shipped Events row left out of the post: switched off.
        (await Sut().SavePathsAsync(Rows(("Shifts", "Co-create")), Actor, ct)).Succeeded.Should().BeTrue();
        _terminology.Edits.Paths.Should().BeEquivalentTo(
            new Dictionary<string, string>(StringComparer.Ordinal) { ["Events"] = "", ["Shifts"] = "Co-create" });
        TerminologyWords.Layer(Shipped, _terminology.Edits).Paths.Keys.Should().BeEquivalentTo("Shifts");

        (await Sut().ResetPathsAsync(Actor, ct)).Succeeded.Should().BeTrue();
        _terminology.Edits.Paths.Should().BeEmpty();
        _terminology.Edits.For("en").Terms.Should().ContainKey("camp", "the words are not the addresses");
    }

    private static List<TerminologyEntryInput> Rows(params (string? Name, string? Text)[] rows) =>
        [.. rows.Select(r => new TerminologyEntryInput(r.Name, r.Text))];

    private static readonly List<TerminologyEntryInput> ShippedTerms = Rows(("volunteer", "co-creator"), ("barrio", "Kiez"));
    private static readonly List<TerminologyEntryInput> ShippedKeys = Rows(("Nav_Shifts", "Co-create"));

    [HumansFact]
    public async Task SaveAsync_KeepsOnlyWhatDiffersFromTheShippedFile_AndAuditsIt()
    {
        var ct = TestContext.Current.CancellationToken;

        // "volunteer" edited, "barrio" removed from the list, "camp" added, the override left as shipped.
        var result = await Sut().SaveAsync(
            "en", Rows(("Volunteer", " maker "), ("camp", "village"), ("", "")), ShippedKeys, [], Actor, ct);

        result.Succeeded.Should().BeTrue();
        var edits = _terminology.Edits.For("en");
        edits.Terms.Should().BeEquivalentTo(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["volunteer"] = "maker", ["barrio"] = "", ["camp"] = "village",
        });
        edits.Keys.Should().BeEmpty();
        TerminologyWords.Layer(Shipped, _terminology.Edits).For("en").Terms.Should().BeEquivalentTo(
            new Dictionary<string, string>(StringComparer.Ordinal) { ["volunteer"] = "maker", ["camp"] = "village" });
        await _auditLog.Received(1).LogAsync(
            SettingsAuditActions.EventSettingsUpdated, AuditEntityTypes.Terminology, Guid.Empty,
            "Terminology en: 3 words, 0 overrides changed.", Actor);
    }

    [HumansFact]
    public async Task SaveAsync_AnEmptyTextSwitchesAShippedEntryOff_AndDropsARowOfTheEditorsOwn()
    {
        var ct = TestContext.Current.CancellationToken;

        await Sut().SaveAsync(
            "en", Rows(("volunteer", ""), ("barrio", "Kiez"), ("camp", " ")), Rows(("Nav_Shifts", "")), [], Actor, ct);

        _terminology.Edits.For("en").Terms.Should().BeEquivalentTo(new Dictionary<string, string>(StringComparer.Ordinal) { ["volunteer"] = "" });
        _terminology.Edits.For("en").Keys.Should().BeEquivalentTo(new Dictionary<string, string>(StringComparer.Ordinal) { ["Nav_Shifts"] = "" });
    }

    [HumansFact]
    public async Task ASaveIsLiveBeforeItReturns_AndRemovingTheEditRevertsIt()
    {
        var ct = TestContext.Current.CancellationToken;
        var sut = Sut();
        _terminology.Text("en", "Nav_Teams").Should().Be("Teams");
        _terminology.Text("de", "Nav_Teams").Should().Be("Teams");

        (await sut.SaveAsync("en", [.. ShippedTerms, new("Teams", "Crews")], ShippedKeys, [], Actor, ct))
            .Succeeded.Should().BeTrue();
        _terminology.Text("en", "Nav_Teams").Should().Be("Crews");
        _terminology.Text("de", "Nav_Teams").Should().Be("Teams", "the edit is for English only");

        (await sut.ResetAsync("en", Actor, ct)).Succeeded.Should().BeTrue();
        _terminology.Text("en", "Nav_Teams").Should().Be("Teams");
        _terminology.Edits.IsEmpty.Should().BeTrue();
        _stored[SettingKeys.Terminology].Should().Be("0");
    }

    [HumansFact]
    public async Task SaveAsync_WithNothingChanged_WritesAndAuditsNothing()
    {
        var result = await Sut().SaveAsync("en", ShippedTerms, ShippedKeys, [], Actor, TestContext.Current.CancellationToken);

        result.Succeeded.Should().BeTrue();
        _stored.Should().BeEmpty();
        _auditLog.ReceivedCalls().Should().BeEmpty();
    }

    [HumansFact]
    public async Task TheStoredEditsSurviveARestart_SplitAcrossValuesOfAtMostAThousandCharacters()
    {
        var ct = TestContext.Current.CancellationToken;
        var terms = Enumerable.Range(0, 150).Select(i => new TerminologyEntryInput($"word{i}", $"Wört {i} & \"co\"")).ToList();
        (await Sut().SaveAsync("de", terms, [], [], Actor, ct)).Succeeded.Should().BeTrue();

        _stored.Values.Should().OnlyContain(value => value.Length <= 1000);
        int.Parse(_stored[SettingKeys.Terminology], System.Globalization.CultureInfo.InvariantCulture).Should().BeGreaterThan(1);

        var afterRestart = new FakeTerminology(Shipped);
        await Sut(afterRestart).LoadAsync(ct);

        afterRestart.Edits.For("de").Terms.Should().BeEquivalentTo(_terminology.Edits.For("de").Terms);
        afterRestart.Edits.For("de").Terms["word149"].Should().Be("Wört 149 & \"co\"");
    }

    [HumansFact]
    public async Task LoadAsync_WithNothingStored_LeavesTheShippedWords()
    {
        await Sut().LoadAsync(TestContext.Current.CancellationToken);

        _terminology.Edits.IsEmpty.Should().BeTrue();
    }

    [HumansTheory]
    [Xunit.InlineData("camp", Payload, "Word row 3", "< and > are not allowed")]
    [Xunit.InlineData("<b>camp</b>", "village", "Word row 3", "< and > are not allowed")]
    [Xunit.InlineData("camp", "village {0}", "Word row 3", "{ or }")]
    [Xunit.InlineData("ca{mp", "village", "Word row 3", "{ or }")]
    [Xunit.InlineData("camp", "vil\u0007lage", "Word row 3", "control characters")]
    [Xunit.InlineData("", "village", "Word row 3", "left-hand field is empty")]
    [Xunit.InlineData("Volunteer", "maker", "Word row 3", "listed twice")]
    public async Task SaveAsync_RefusesABadWord_NamingTheRow(string word, string replacement, string row, string reason)
    {
        var result = await Sut().SaveAsync(
            "en", [.. ShippedTerms, new(word, replacement)], ShippedKeys, [], Actor, TestContext.Current.CancellationToken);

        await AssertRefusedAsync(result, row, reason);
    }

    [HumansTheory]
    [Xunit.InlineData("Nav_Teams", Payload, "< and > are not allowed")]
    [Xunit.InlineData("No_Such_Key", "Text", "no text has this key")]
    [Xunit.InlineData("Welcome", "Hello", "must keep exactly the placeholders of the original: {0}")]
    [Xunit.InlineData("Welcome", "Hello {0} and {1}", "must keep exactly the placeholders")]
    [Xunit.InlineData("Welcome", "Hello {0} {", "must keep exactly the placeholders")]
    [Xunit.InlineData("Nav_Teams", "Crews {0}", "has no placeholders")]
    [Xunit.InlineData("Step", "Sign in now", "carries HTML markup and cannot be overridden")]
    [Xunit.InlineData("Entity", "Fish and chips", "carries HTML markup and cannot be overridden")]
    public async Task SaveAsync_RefusesABadOverride_NamingTheRow(string key, string text, string reason)
    {
        var result = await Sut().SaveAsync(
            "en", ShippedTerms, [.. ShippedKeys, new(key, text)], [], Actor, TestContext.Current.CancellationToken);

        await AssertRefusedAsync(result, "Override row 2", reason);
    }

    [HumansFact]
    public async Task SaveAsync_AcceptsAnOverrideThatKeepsItsPlaceholders_AndOrdinaryPunctuation()
    {
        var result = await Sut().SaveAsync(
            "en", [.. ShippedTerms, new("camp", "Ana's \"village\" & co")],
            [.. ShippedKeys, new("Welcome", "Hello {0}!")], [], Actor, TestContext.Current.CancellationToken);

        result.Succeeded.Should().BeTrue();
        _terminology.Edits.For("en").Terms["camp"].Should().Be("Ana's \"village\" & co");
        _terminology.Edits.For("en").Keys["Welcome"].Should().Be("Hello {0}!");
    }

    [HumansFact]
    public async Task SaveAsync_RefusesTooManyRows_TooLongATextAndAnUnknownLanguage()
    {
        var ct = TestContext.Current.CancellationToken;
        var tooMany = Enumerable.Range(0, TerminologyEditor.MaxRows + 1)
            .Select(i => new TerminologyEntryInput($"word{i}", "x")).ToList();

        await AssertRefusedAsync(await Sut().SaveAsync("en", tooMany, [], [], Actor, ct), "Words", "at most 200 rows");
        await AssertRefusedAsync(
            await Sut().SaveAsync("en", Rows(("camp", new string('x', 301))), [], [], Actor, ct), "Word row 1", "at most 300");
        await AssertRefusedAsync(await Sut().SaveAsync("pt", ShippedTerms, [], [], Actor, ct), "Unknown", "language");
        await AssertRefusedAsync(await Sut().ResetAsync("xx", Actor, ct), "Unknown", "language");
    }

    [HumansFact]
    public async Task Describe_MarksWhereEachRowComesFrom_AndShowsTheStockTextOfAnOverride()
    {
        var ct = TestContext.Current.CancellationToken;
        await Sut().SaveAsync(
            "en", Rows(("volunteer", "maker"), ("barrio", ""), ("camp", "village")),
            Rows(("Nav_Shifts", "Co-create"), ("Nav_Teams", "Crews")), [], Actor, ct);

        var language = Sut().Describe("en");

        language.Terms.Should().BeEquivalentTo(new[]
        {
            new TerminologyRow("barrio", "", TerminologyRowSource.Removed, "Kiez"),
            new TerminologyRow("camp", "village", TerminologyRowSource.Added),
            new TerminologyRow("volunteer", "maker", TerminologyRowSource.Edited, "co-creator"),
        });
        language.Keys.Should().BeEquivalentTo(new[]
        {
            new TerminologyRow("Nav_Shifts", "Co-create", TerminologyRowSource.File, "Co-create", "Volunteer"),
            new TerminologyRow("Nav_Teams", "Crews", TerminologyRowSource.Added, null, "Teams"),
        });
        language.Preview.Should().Contain(new TerminologyPreview("Nav_Shifts", "Volunteer", "Co-create"));
        Sut().Describe("fr").Terms.Should().BeEmpty();
    }

    private static readonly TerminologyWords ShippedNamed = TerminologyWords.Parse("""
        { "en": { "named": { "guide-entry": { "one": "workshop", "other": "workshops" } } } }
        """);

    private static List<TerminologyNamedInput> Named(params (string Form, string? Text)[] forms) =>
        [.. forms.Select(f => new TerminologyNamedInput("guide-entry", f.Form, f.Text))];

    [HumansFact]
    public async Task Describe_ListsEveryNamedTermTheCodeKnows_WithItsStockFormsAsHints()
    {
        var stock = Sut().Describe("de").Named.Should().ContainSingle(t => t.Name == "guide-entry").Subject;
        stock.Source.Should().Be(TerminologyRowSource.Stock);
        stock.Forms.Should().StartWith(
        [
            new TerminologyNamedForm("one", "", "Veranstaltung"),
            new TerminologyNamedForm("other", "", "Veranstaltungen"),
        ]);

        var shipped = Sut(new FakeTerminology(ShippedNamed)).Describe("en").Named.Single();
        shipped.Source.Should().Be(TerminologyRowSource.File);
        shipped.Forms.Should().BeEquivalentTo(new[]
        {
            new TerminologyNamedForm("one", "workshop", "event", "workshop"),
            new TerminologyNamedForm("other", "workshops", "events", "workshops"),
        });
        shipped.Badge.FileText.Should().Be("workshop / workshops");
    }

    [HumansFact]
    public async Task SaveAsync_StoresANamedTermOnlyWhenItDiffersFromTheShippedOne_AndEmptyFormsSwitchItOff()
    {
        var ct = TestContext.Current.CancellationToken;
        var terminology = new FakeTerminology(ShippedNamed);
        var sut = Sut(terminology);

        // As shipped: not an edit.
        (await sut.SaveAsync("en", [], [], Named(("one", "workshop"), ("other", " workshops ")), Actor, ct)).Succeeded.Should().BeTrue();
        terminology.Edits.IsEmpty.Should().BeTrue();

        (await sut.SaveAsync("en", [], [], Named(("one", "session"), ("other", "sessions")), Actor, ct)).Succeeded.Should().BeTrue();
        terminology.Edits.For("en").Named["guide-entry"].Should().BeEquivalentTo(
            new Dictionary<string, string>(StringComparer.Ordinal) { ["one"] = "session", ["other"] = "sessions" });
        sut.Describe("en").Named.Single().Source.Should().Be(TerminologyRowSource.Edited);
        await _auditLog.Received(1).LogAsync(
            SettingsAuditActions.EventSettingsUpdated, AuditEntityTypes.Terminology, Guid.Empty,
            "Terminology en: 0 words, 0 overrides, 1 named terms changed.", Actor);

        // A save that posts no named term (another client, an older form) leaves the stored one alone.
        (await sut.SaveAsync("en", [], [], [], Actor, ct)).Succeeded.Should().BeTrue();
        terminology.Edits.For("en").Named.Should().ContainKey("guide-entry");

        // Every form emptied: the shipped term is switched off, and the stock word is back.
        (await sut.SaveAsync("en", [], [], Named(("one", ""), ("other", " ")), Actor, ct)).Succeeded.Should().BeTrue();
        terminology.Edits.For("en").Named["guide-entry"].Should().BeEmpty();
        TerminologyWords.Layer(ShippedNamed, terminology.Edits).For("en").Named.Should().BeEmpty();
        sut.Describe("en").Named.Single().Source.Should().Be(TerminologyRowSource.Removed);

        var afterRestart = new FakeTerminology(ShippedNamed);
        await Sut(afterRestart).LoadAsync(ct);
        afterRestart.Edits.For("en").Named["guide-entry"].Should().BeEmpty();

        (await sut.ResetAsync("en", Actor, ct)).Succeeded.Should().BeTrue();
        terminology.Edits.IsEmpty.Should().BeTrue();
    }

    [HumansTheory]
    [Xunit.InlineData("guide-entry", "one", Payload, "< and > are not allowed")]
    [Xunit.InlineData("guide-entry", "one", "work{0}shop", "{ or }")]
    [Xunit.InlineData("guide-entry", "one", "work\u0007shop", "control characters")]
    [Xunit.InlineData("guide-entry", "other", "workshops", "the singular is required")]
    [Xunit.InlineData("guide-entry", "On<e", "workshop", "is not a form name")]
    [Xunit.InlineData("made-up", "one", "workshop", "there is no such term")]
    public async Task SaveAsync_RefusesABadNamedForm_NamingTheTerm(string term, string form, string text, string reason)
    {
        var result = await Sut().SaveAsync(
            "en", ShippedTerms, ShippedKeys, [new(term, form, text)], Actor, TestContext.Current.CancellationToken);

        await AssertRefusedAsync(result, $"Named term \"{term}\"", reason);
    }

    [HumansFact]
    public async Task SaveAsync_RefusesANamedFormThatIsTooLong()
    {
        var result = await Sut().SaveAsync(
            "en", ShippedTerms, ShippedKeys, Named(("one", new string('x', 301))), Actor, TestContext.Current.CancellationToken);

        await AssertRefusedAsync(result, "Named term \"guide-entry\"", "at most 300");
    }

    private async Task AssertRefusedAsync(EventSettingsSaveResult result, string row, string reason)
    {
        result.Succeeded.Should().BeFalse();
        result.ErrorMessage.Should().Contain(row).And.Contain(reason);
        _terminology.Edits.IsEmpty.Should().BeTrue();
        await _repository.DidNotReceiveWithAnyArgs().SetValuesAsync(default!, default);
        _auditLog.ReceivedCalls().Should().BeEmpty();
    }

    /// <summary>The Shell's side, reduced to what the service needs: a few stock texts and naive replacement.</summary>
    internal sealed class FakeTerminology(TerminologyWords shipped) : ITerminologyEdits
    {
        private static readonly Dictionary<string, string> Stock = new(StringComparer.Ordinal)
        {
            ["Nav_Shifts"] = "Volunteer",
            ["Nav_Teams"] = "Teams",
            ["Welcome"] = "Welcome, {0}",
            ["Step"] = "<strong>Sign in</strong> with your account",
            ["Entity"] = "Fish &amp; chips",
        };

        public TerminologyWords Shipped => shipped;

        public TerminologyWords Edits { get; private set; } = TerminologyWords.Empty;

        public void SetEdits(TerminologyWords edits) => Edits = edits;

        public string? StockText(string culture, string key) => Stock.GetValueOrDefault(key);

        public string? Text(string culture, string key)
        {
            if (StockText(culture, key) is not { } stock)
                return null;

            var words = TerminologyWords.Layer(Shipped, Edits).For(culture);
            return words.Keys.TryGetValue(key, out var text)
                ? text
                : words.Terms.Aggregate(stock, (current, term) =>
                    current.Replace(term.Key, term.Value, StringComparison.OrdinalIgnoreCase));
        }
    }
}
