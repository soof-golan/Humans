using System.Globalization;
using System.Text.Encodings.Web;
using AwesomeAssertions;
using Humans.Base;
using Humans.Base.Interfaces;
using Humans.Base.Localization;
using Humans.Web.Extensions;
using Humans.Web.Localization;
using Humans.Web.Tests.Architecture.Ratchet;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace Humans.Web.Tests.Localization;

public class TerminologyTests
{
    private const string Sample = """
        {
          // comments and trailing commas are fine
          "en": {
            "terms": {
              "volunteer": "co-creator",
              "volunteers": "co-creators",
              "barrio": "Kiez",
              "asociado": "Verein member",
              "an asociado": "a Verein member",
            },
            "keys": {
              "Nav_Shifts": "Co-create",
              "SharedResource:Nav_Teams": "Crews",
              "OtherResource:Nav_Admin": "never used",
              "Dashboard_TermExpires": "Until {0}, volunteer",
              "No_Such_Key": "Made up",
            }
          }
        }
        """;

    // What an attacker with write access to the words would try. Nothing below goes through save validation.
    private const string Payload = "\"><img src=x onerror=alert(1)>";

    private static readonly ResourceManagerStringLocalizerFactory Stock =
        new(Options.Create(new LocalizationOptions()), NullLoggerFactory.Instance);

    private static readonly string Directory =
        Path.Combine(RatchetTestRunner.LocateRepoRoot(), "src", "Humans.Web", "Terminology");

    private static Terminology New(string json) => new(TerminologyWords.Parse(json), Stock);

    private static Terminology Attack(string terms = "{}", string keys = "{}") => New(
        $$"""{ "en": { "terms": {{terms.Replace("PAYLOAD", System.Text.Json.JsonSerializer.Serialize(Payload), StringComparison.Ordinal)}}, "keys": {{keys.Replace("PAYLOAD", System.Text.Json.JsonSerializer.Serialize(Payload), StringComparison.Ordinal)}} } }""");

    private static string Replace(string text, string json = Sample, string culture = "en") =>
        New(json).For(CultureInfo.GetCultureInfo(culture))!.Replace(text, html: false);

    private static T In<T>(string culture, Func<T> read)
    {
        var before = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
        try
        {
            return read();
        }
        finally
        {
            CultureInfo.CurrentUICulture = before;
        }
    }

    private static Type Set(string name) => name is "SharedResource"
        ? typeof(SharedResource)
        : SectionDiscoveryExtensions.SectionResourceTypes().Single(t => string.Equals(t.Name, name, StringComparison.Ordinal));

    private static IStringLocalizer Plain(Terminology terminology, string set = "SharedResource") =>
        new TerminologyStringLocalizerFactory(Stock, terminology).Create(Set(set));

    private static IHtmlLocalizer Html(Terminology terminology, string set = "SharedResource") =>
        new TerminologyHtmlLocalizerFactory(Stock, terminology).Create(Set(set));

    private static string Render(LocalizedHtmlString html)
    {
        using var writer = new StringWriter();
        html.WriteTo(writer, HtmlEncoder.Default);
        return writer.ToString();
    }

    private static Terminology Kiezburn()
    {
        var load = Terminology.Load(Directory, "kiezburn");
        load.Problem.Should().BeNull();
        return new Terminology(load.Words, Stock);
    }

    [HumansFact]
    public void Term_ReplacesWholeWordsOnly()
    {
        Replace("One volunteer, two volunteers.").Should().Be("One co-creator, two co-creators.");
        Replace("volunteering prevolunteer volunteer_id volunteer2").Should().Be("volunteering prevolunteer volunteer_id volunteer2");
        Replace("the volunteer's shift (volunteer) non-volunteer").Should().Be("the co-creator's shift (co-creator) non-co-creator");
    }

    [HumansFact]
    public void Replacement_TakesTheReplacedWordsCase()
    {
        Replace("Volunteer volunteer VOLUNTEER").Should().Be("Co-creator co-creator CO-CREATOR");
        // A replacement the file capitalises stays capitalised.
        Replace("a barrio, the Barrio, BARRIO").Should().Be("a Kiez, the Kiez, KIEZ");
    }

    [HumansFact]
    public void LongestTerm_Wins()
    {
        Replace("Become an Asociado. An  asociado votes. The asociado.")
            .Should().Be("Become a Verein member. A Verein member votes. The Verein member.");
    }

    [HumansFact]
    public void NonWordTokens_AreLeftAlone()
    {
        const string json = """{ "en": { "terms": { "volunteer": "co-creator", "0": "zero" } } }""";

        Replace("{0} volunteer {0:volunteer}", json).Should().Be("{0} co-creator {0:volunteer}");
        Replace("""<a href="/volunteer" class="volunteer">volunteer</a>""", json)
            .Should().Be("""<a href="/volunteer" class="volunteer">co-creator</a>""");
        Replace("See https://example.org/volunteer or www.example.org/volunteer, mail volunteer@example.org, go to /volunteer/shifts", json)
            .Should().Be("See https://example.org/volunteer or www.example.org/volunteer, mail volunteer@example.org, go to /volunteer/shifts");
    }

    [HumansFact]
    public void String_PassesTheTermsOnce()
    {
        const string json = """{ "en": { "terms": { "volunteers": "pending", "pending": "waiting" } } }""";

        In("en", () => Plain(New(json))["Admin_PendingVolunteers"].Value).Should().Be("Waiting Pending");
        Render(In("en", () => Html(New(json))["Admin_PendingVolunteers"])).Should().Be("Waiting Pending");
    }

    [HumansFact]
    public void MissingCulture_ChangesNothing()
    {
        var terminology = New(Sample);

        terminology.For(CultureInfo.GetCultureInfo("fr")).Should().BeNull();
        terminology.For(CultureInfo.InvariantCulture).Should().BeNull();
        terminology.For(CultureInfo.GetCultureInfo("en-GB")).Should().NotBeNull();
        In("fr", () => terminology.Apply("volunteer")).Should().Be("volunteer");
        In("en-GB", () => terminology.Apply("volunteer")).Should().Be("co-creator");
        In("fr", () => Plain(terminology)["Nav_Shifts"].Value)
            .Should().Be(In("fr", () => Stock.Create(typeof(SharedResource))["Nav_Shifts"].Value));
    }

    [HumansFact]
    public void KeyOverride_WinsWithinItsResourceSet()
    {
        var localizer = Plain(New(Sample));

        In("en", () => localizer["Nav_Shifts"].Value).Should().Be("Co-create");
        In("en", () => localizer["Nav_Teams"].Value).Should().Be("Crews");
        In("en", () => localizer["Nav_Admin"].Value).Should().Be("Admin");
        // The override is exact text: its own "volunteer" is not rewritten, and neither is the argument.
        In("en", () => localizer["Dashboard_TermExpires", "volunteer"].Value).Should().Be("Until volunteer, volunteer");
    }

    [HumansFact]
    public void AMissingKeyStillRendersAsItself_UnlessOverridden()
    {
        var localizer = Plain(New(Sample));

        var missing = In("en", () => localizer["volunteer"]);
        missing.ResourceNotFound.Should().BeTrue();
        missing.Value.Should().Be("volunteer");
        In("en", () => localizer["No_Such_Key"]).Value.Should().Be("Made up");
    }

    [HumansFact]
    public void FormatArguments_AreNeverRewritten()
    {
        var stock = Stock.Create(Set("CampsResource"));
        var withPlaceholder = stock.GetAllStrings(includeParentCultures: true)
            .First(s => s.Value.Contains("{0}", StringComparison.Ordinal)).Name;

        In("en", () => Plain(Kiezburn(), "CampsResource")[withPlaceholder, "Barrio volunteer"].Value)
            .Should().Contain("Barrio volunteer");
    }

    [HumansFact]
    public void WordsInEffect_AreShippedFilePlusEdits()
    {
        var terminology = Kiezburn();
        var localizer = Plain(terminology);

        terminology.SetEdits(TerminologyWords.Parse("""
            { "en": { "terms": { "volunteer": "maker", "barrios": "" }, "keys": { "Nav_Shifts": "", "Nav_Teams": "Crews" } } }
            """));

        // An edit replaces the shipped entry of the same name and adds its own.
        In("en", () => localizer["Admin_PendingVolunteers"].Value).Should().Be("Pending Co-creators");
        In("en", () => localizer["Nav_Teams"].Value).Should().Be("Crews");
        // An empty edit removes the shipped entry: the override is gone, so the edited term applies to the stock text.
        In("en", () => localizer["Nav_Shifts"].Value).Should().Be("Maker");
        In("en", () => localizer["Camp_Plural"].Value).Should().Be("Barrios");
        // A culture the edits do not name keeps its shipped words.
        In("de", () => localizer["Nav_Shifts"].Value).Should().Be("Mitgestalten");
    }

    [HumansFact]
    public void Edit_IsLiveAtOnce()
    {
        var terminology = new Terminology(TerminologyWords.Empty, Stock);
        var localizer = Plain(terminology);
        terminology.IsEmpty.Should().BeTrue();
        In("en", () => localizer["Nav_Shifts"].Value).Should().Be("Volunteer");

        terminology.SetEdits(TerminologyWords.Parse("""{ "en": { "terms": { "volunteer": "co-creator" } } }"""));
        In("en", () => localizer["Nav_Shifts"].Value).Should().Be("Co-creator");
        In("en", () => terminology.Apply("Volunteers")).Should().Be("Volunteers");

        terminology.SetEdits(TerminologyWords.Empty);
        In("en", () => localizer["Nav_Shifts"].Value).Should().Be("Volunteer");
        terminology.IsEmpty.Should().BeTrue();
    }

    [HumansFact]
    public void StockText_FindsAKeyInAnyResourceSet()
    {
        var terminology = Kiezburn();

        terminology.StockText("en", "Nav_Shifts").Should().Be("Volunteer");
        terminology.StockText("en", "SharedResource:Nav_Shifts").Should().Be("Volunteer");
        terminology.StockText("en", "EventsResource:Nav_Shifts").Should().BeNull();
        terminology.StockText("en", "No_Such_Key").Should().BeNull();
        terminology.StockText("en", "Events_BrowseTitle").Should().Be("Browse Events");
        terminology.Text("en", "Nav_Shifts").Should().Be("Co-create");
        terminology.Text("de", "Camp_Plural").Should().Be("Kieze");
        terminology.Text("es", "Camp_Plural").Should().Be("Barrios");
    }

    [HumansFact]
    public void Unconfigured_EveryLookupFallsStraightThroughToTheStockLocalizer()
    {
        var services = new ServiceCollection().AddLogging().AddLocalization();

        var problem = services.AddTerminology(new ConfigurationBuilder().Build(), AppContext.BaseDirectory);

        problem.Should().BeNull();
        using var provider = services.BuildServiceProvider();
        provider.GetRequiredService<Terminology>().IsEmpty.Should().BeTrue();
        provider.GetRequiredService<Terminology>().For(CultureInfo.GetCultureInfo("en")).Should().BeNull();
        provider.GetRequiredService<ITerminology>().Apply("volunteer").Should().Be("volunteer");
        var localizer = provider.GetRequiredService<IStringLocalizer<SharedResource>>();
        In("en", () => localizer["Nav_Shifts"].Value).Should().Be("Volunteer");
        In("en", () => localizer["Dashboard_TermExpires", "May"].Value).Should().Be("Term expires: May");
    }

    [HumansFact]
    public void Configured_BothKindsOfLocalizerGoThroughTheTerminology()
    {
        var services = new ServiceCollection().AddLogging().AddLocalization();
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection([new("Branding:Terminology", "kiezburn")])
            .Build();

        var problem = services.AddTerminology(
            configuration, Path.Combine(RatchetTestRunner.LocateRepoRoot(), "src", "Humans.Web"));
        // As Program.cs does after it: MVC's own registration must not displace the decorating HTML factory.
        services.AddMvcCore().AddViewLocalization();

        problem.Should().BeNull();
        using var provider = services.BuildServiceProvider();
        provider.GetRequiredService<IHtmlLocalizerFactory>().Should().BeOfType<TerminologyHtmlLocalizerFactory>();
        In("en", () => provider.GetRequiredService<IStringLocalizer<SharedResource>>()["Nav_Shifts"].Value)
            .Should().Be("Co-create");
        Render(In("en", () => provider.GetRequiredService<IHtmlLocalizer<SharedResource>>()["Nav_Shifts"]))
            .Should().Be("Co-create");
    }

    [HumansFact]
    public void UnknownOrUnsafeName_IsReported()
    {
        var unknown = Terminology.Load(Directory, "nosuchfestival");
        unknown.Words.IsEmpty.Should().BeTrue();
        unknown.Problem.Should().Contain("nosuchfestival").And.Contain("kiezburn");

        Terminology.Load(Directory, "../kiezburn").Problem.Should().Contain("lowercase letters");
        Terminology.Load(Directory, null).Should().Be(new TerminologyLoad(TerminologyWords.Empty, null));
    }

    [HumansTheory]
    [InlineData("""{ "en": { "terms": { "volunteer": """)]
    [InlineData("""{ "en": [] }""")]
    [InlineData("""{ "en": { "term": { "volunteer": "co-creator" } } }""")]
    [InlineData("""{ "en": { "terms": { "volunteer": 3 } } }""")]
    [InlineData("""{ "klingon-xx-yy": { "terms": { "volunteer": "co-creator" } } }""")]
    public void MalformedFile_IsReported(string json)
    {
        var directory = System.IO.Directory.CreateTempSubdirectory("terminology-test").FullName;
        try
        {
            File.WriteAllText(Path.Combine(directory, "broken.json"), json);

            var load = Terminology.Load(directory, "broken");

            load.Words.IsEmpty.Should().BeTrue();
            load.Problem.Should().StartWith("Branding:Terminology = \"broken\" is ignored");
        }
        finally
        {
            System.IO.Directory.Delete(directory, recursive: true);
        }
    }

    [HumansFact]
    public void ShippedKiezburnFile_ResolvesItsWords()
    {
        var terminology = Kiezburn();
        var shared = Plain(terminology);

        In("en", () => shared["Nav_Shifts"].Value).Should().Be("Co-create");
        In("en", () => shared["Nav_Events"].Value).Should().Be("Workshops");
        In("en", () => shared["Camp_Plural"].Value).Should().Be("Kieze");
        In("en", () => shared["Admin_PendingVolunteers"].Value).Should().Be("Pending Co-creators");
        In("en", () => Plain(terminology, "GovernanceResource")["Governance_Application_SignificantContributionRequired"].Value)
            .Should().Be("Please describe your most significant contribution for a Verein member application.");
        In("en", () => terminology.Apply("Barrio Leads")).Should().Be("Kiez Leads");
        In("en", () => terminology.Apply("Asociados")).Should().Be("Verein members");
        In("en", () => terminology.Apply("Welcome to Nobodies Collective.")).Should().Be("Welcome to Kiez Burn e.V.");
        In("en", () => terminology.Apply("Nobodies Collective members")).Should().Be("Kiez Burn e.V. members");
        In("en", () => terminology.Apply("Colaboradors")).Should().Be("Active members");
        In("en", () => terminology.Apply("A Colaborador applied")).Should().Be("An active member applied");
        In("en", () => shared["Enum_MembershipTier_Colaborador"].Value).Should().Be("Active member");
        In("en", () => shared["Enum_SystemTeamType_Colaboradors"].Value).Should().Be("Active members");
        In("en", () => Plain(terminology, "GovernanceResource")["Governance_Application_InvalidTier"].Value)
            .Should().Be("Please select active member or Verein member for your application.");

        In("de", () => shared["Nav_Shifts"].Value).Should().Be("Mitgestalten");
        In("de", () => shared["Nav_Events"].Value).Should().Be("Workshops");
        In("de", () => shared["Camp_Plural"].Value).Should().Be("Kieze");
        In("de", () => shared["Admin_PendingVolunteers"].Value).Should().Be("Ausstehende Co-Creators");
        In("de", () => shared["Privacy_Legal_Consent"].Value).Should().Contain("freiwillig");
        In("de", () => terminology.Apply("Volunteers")).Should().Be("Co-Creators");
        In("de", () => terminology.Apply("Asociados")).Should().Be("Vereinsmitglieder");
        In("de", () => terminology.Apply("Colaboradores")).Should().Be("Aktive Mitglieder");
        In("de", () => shared["Enum_MembershipTier_Colaborador"].Value).Should().Be("Aktives Mitglied");
        In("de", () => Plain(terminology, "GovernanceResource")["Governance_ApprovedMessageColaborador"].Value)
            .Should().Be("Sie sind ein genehmigtes aktives Mitglied von Kiez Burn e.V.");

        // The other shipped languages keep the stock words.
        In("es", () => shared["Camp_Plural"].Value).Should().Be("Barrios");
    }

    /// <summary>
    /// A shipped file is not validated on save, so its rules are pinned here: an override names a real key, keeps its
    /// placeholders and does not target a text that carries markup (it would be ignored), and no word holds markup.
    /// </summary>
    [HumansFact]
    public void ShippedFiles_KeepTheSavedEditRules()
    {
        var problems = new List<string>();

        foreach (var file in System.IO.Directory.EnumerateFiles(Directory, "*.json"))
        {
            var name = Path.GetFileNameWithoutExtension(file);
            var load = Terminology.Load(Directory, name);
            load.Problem.Should().BeNull();
            var terminology = new Terminology(load.Words, Stock);

            foreach (var (culture, entries) in load.Words.Cultures)
            {
                problems.AddRange(entries.Terms
                    .Where(e => (e.Key + e.Value).IndexOfAny(['<', '>', '{', '}']) >= 0)
                    .Concat(entries.Keys.Where(e => e.Value.IndexOfAny(['<', '>']) >= 0))
                    .Select(e => $"{name}/{culture}/{e.Key}: markup or braces in a word"));

                foreach (var (term, forms) in entries.Named)
                {
                    if (!NamedTerms.Names.Contains(term, StringComparer.Ordinal))
                        problems.Add($"{name}/{culture}/{term}: no such named term");
                    if (!forms.ContainsKey(NamedTerms.One) || !forms.ContainsKey(NamedTerms.Other))
                        problems.Add($"{name}/{culture}/{term}: a named term needs its singular and its plural");
                    problems.AddRange(forms
                        .Where(f => f.Value.IndexOfAny(['<', '>', '{', '}']) >= 0 || f.Value.Any(char.IsControl) || f.Value.Length > 300)
                        .Select(f => $"{name}/{culture}/{term}/{f.Key}: markup, braces or a control character in a form"));
                }

                foreach (var (key, text) in entries.Keys)
                {
                    if (terminology.StockText(culture, key) is not { } stock)
                        problems.Add($"{name}/{culture}/{key}: no such resource key");
                    else if (TerminologyWords.HasMarkup(stock))
                        problems.Add($"{name}/{culture}/{key}: the stock text carries markup, so the override is ignored");
                    else if (!TerminologyWords.Placeholders(stock).SetEquals(TerminologyWords.Placeholders(text)))
                        problems.Add($"{name}/{culture}/{key}: placeholders differ from the stock string");
                }
            }
        }

        problems.Should().BeEmpty();
    }

    [HumansFact]
    public void PlainLocalizer_ReturnsAReplacementVerbatim()
    {
        var value = In("en", () => Plain(Attack(terms: """{ "volunteers": PAYLOAD }"""))["Admin_PendingVolunteers"].Value);

        // The stock text is plain, so the value is plain text: pre-encoding it here would double-encode in Razor.
        value.Should().Be("Pending " + Payload);
        HtmlEncoder.Default.Encode(value).Should().NotContain("<img").And.NotContain("\">");
    }

    [HumansFact]
    public void HtmlLocalizer_EmitsAReplacementEncoded()
    {
        var localizer = Html(Attack(terms: """{ "volunteers": PAYLOAD, "expires": PAYLOAD }"""));

        var plain = Render(In("en", () => localizer["Admin_PendingVolunteers"]));
        var formatted = Render(In("en", () => localizer["Dashboard_TermExpires", "<b>May</b>"]));
        var raw = In("en", () => localizer["Admin_PendingVolunteers"].Value);

        foreach (var html in new[] { plain, formatted, raw })
            html.Should().NotContain("<img").And.NotContain("\">").And.Contain("&lt;img src=x onerror=alert(1)&gt;");
        formatted.Should().Contain("&lt;b&gt;May&lt;/b&gt;");
    }

    [HumansFact]
    public void MarkupText_GetsItsReplacementsEncoded()
    {
        var terminology = Attack(terms: """{ "account": PAYLOAD }""");

        In("en", () => Stock.Create(typeof(SharedResource))["Home_Step1"].Value).Should().Contain("<strong>");
        foreach (var value in new[]
                 {
                     In("en", () => Plain(terminology)["Home_Step1"].Value),
                     In("en", () => Html(terminology)["Home_Step1"].Value),
                 })
        {
            value.Should().Contain("<strong>", "the stock markup is trusted and kept")
                .And.NotContain("<img").And.Contain("&lt;img");
        }
    }

    [HumansFact]
    public void MarkupTextOverride_IsNotApplied()
    {
        var terminology = Attack(keys: """{ "Home_Step1": PAYLOAD }""");
        var stock = In("en", () => Stock.Create(typeof(SharedResource))["Home_Step1"].Value);

        In("en", () => Plain(terminology)["Home_Step1"].Value).Should().Be(stock);
        In("en", () => Html(terminology)["Home_Step1"].Value).Should().Be(stock);
        terminology.Text("en", "Home_Step1").Should().Be(stock);
    }

    [HumansFact]
    public void PlainTextOverride_IsEncodedOnHtmlPath()
    {
        var terminology = Attack(keys: """{ "Admin_PendingVolunteers": PAYLOAD }""");

        In("en", () => Plain(terminology)["Admin_PendingVolunteers"].Value).Should().Be(Payload);
        Render(In("en", () => Html(terminology)["Admin_PendingVolunteers"]))
            .Should().NotContain("<img").And.Contain("&lt;img");
    }

    [HumansFact]
    public void HtmlEmailFragment_IsEncodedWithoutMarkup()
    {
        var terminology = Attack(terms: """{ "Hi": PAYLOAD, "Legal": PAYLOAD }""");

        In("en", () => Stock.Create(Set("GrantsResource"))["Grants_Email_Greeting_Generic"].Value).Should().Be("Hi,");
        In("en", () => Plain(terminology, "GrantsResource")["Grants_Email_Greeting_Generic"].Value)
            .Should().NotContain("<img").And.Contain("&lt;img");
        In("en", () => Plain(terminology, "ConsentResource")["Consent_Email_ReConsentRequired_Subject_Multiple"].Value)
            .Should().Contain(Payload);
    }

    [HumansFact]
    public void Braces_CannotBreakFormatting()
    {
        var terminology = New("""
            { "en": { "terms": { "expires": "ends {1} {" }, "keys": { "Dashboard_Welcome": "Hi {0} {", "Nav_Teams": "{0}" } } }
            """);
        var localizer = Plain(terminology);

        In("en", () => localizer["Dashboard_TermExpires", "May"].Value).Should().Be("Term ends 1 : May");
        // An override whose braces do not match the stock text's placeholders is dropped.
        In("en", () => localizer["Dashboard_Welcome", "Ana"].Value).Should().Be("Welcome, Ana");
        In("en", () => localizer["Nav_Teams"].Value).Should().Be("Teams");
    }
}
