using System.Globalization;
using System.Text.RegularExpressions;
using AwesomeAssertions;
using Humans.Base;
using Humans.Base.Interfaces;
using Humans.Web.Extensions;
using Humans.Web.Localization;
using Humans.Web.Tests.Architecture.Ratchet;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace Humans.Web.Tests.Localization;

public partial class TerminologyTests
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
              "Dashboard_Welcome": "Hi {0}, volunteer",
              "No_Such_Key": "Made up",
            }
          }
        }
        """;

    private static readonly ResourceManagerStringLocalizerFactory Stock =
        new(Options.Create(new LocalizationOptions()), NullLoggerFactory.Instance);

    private static string Replace(string text, string json = Sample, string culture = "en") =>
        Terminology.Parse(json).For(CultureInfo.GetCultureInfo(culture))!.Replace(text);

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

    private static IStringLocalizer Shared(Terminology terminology) =>
        new TerminologyStringLocalizerFactory(Stock, terminology).Create(typeof(SharedResource));

    private static Terminology Kiezburn()
    {
        var load = Terminology.Load(
            Path.Combine(RatchetTestRunner.LocateRepoRoot(), "src", "Humans.Web", "Terminology"), "kiezburn");
        load.Problem.Should().BeNull();
        return load.Terminology;
    }

    [HumansFact]
    public void ATermReplacesWholeWordsOnly()
    {
        Replace("One volunteer, two volunteers.").Should().Be("One co-creator, two co-creators.");
        Replace("volunteering prevolunteer volunteer_id volunteer2").Should().Be("volunteering prevolunteer volunteer_id volunteer2");
        Replace("the volunteer's shift (volunteer) non-volunteer").Should().Be("the co-creator's shift (co-creator) non-co-creator");
    }

    [HumansFact]
    public void AReplacementTakesTheCaseOfTheWordItReplaces()
    {
        Replace("Volunteer volunteer VOLUNTEER").Should().Be("Co-creator co-creator CO-CREATOR");
        // A replacement the file capitalises stays capitalised.
        Replace("a barrio, the Barrio, BARRIO").Should().Be("a Kiez, the Kiez, KIEZ");
    }

    [HumansFact]
    public void TheLongestTermWins_AndAPhraseMatchesAcrossAnyWhitespace()
    {
        Replace("Become an Asociado. An  asociado votes. The asociado.")
            .Should().Be("Become a Verein member. A Verein member votes. The Verein member.");
    }

    [HumansFact]
    public void PlaceholdersTagsUrlsEmailsAndPathsAreLeftAlone()
    {
        const string json = """{ "en": { "terms": { "volunteer": "co-creator", "0": "zero" } } }""";

        Replace("{0} volunteer {0:volunteer}", json).Should().Be("{0} co-creator {0:volunteer}");
        Replace("""<a href="/volunteer" class="volunteer">volunteer</a>""", json)
            .Should().Be("""<a href="/volunteer" class="volunteer">co-creator</a>""");
        Replace("See https://example.org/volunteer or www.example.org/volunteer, mail volunteer@example.org, go to /volunteer/shifts", json)
            .Should().Be("See https://example.org/volunteer or www.example.org/volunteer, mail volunteer@example.org, go to /volunteer/shifts");
    }

    [HumansFact]
    public void ACultureMissingFromTheFileChangesNothing_AndARegionUsesItsLanguage()
    {
        var terminology = Terminology.Parse(Sample);

        terminology.For(CultureInfo.GetCultureInfo("fr")).Should().BeNull();
        terminology.For(CultureInfo.InvariantCulture).Should().BeNull();
        terminology.For(CultureInfo.GetCultureInfo("en-GB")).Should().NotBeNull();
        In("fr", () => terminology.Apply("volunteer")).Should().Be("volunteer");
        In("en-GB", () => terminology.Apply("volunteer")).Should().Be("co-creator");
        In("fr", () => Shared(terminology)["Nav_Shifts"].Value)
            .Should().Be(In("fr", () => Stock.Create(typeof(SharedResource))["Nav_Shifts"].Value));
    }

    [HumansFact]
    public void AKeyOverrideWinsOverTermsAndIsScopedByItsResourceSet()
    {
        var localizer = Shared(Terminology.Parse(Sample));

        In("en", () => localizer["Nav_Shifts"].Value).Should().Be("Co-create");
        In("en", () => localizer["Nav_Teams"].Value).Should().Be("Crews");
        In("en", () => localizer["Nav_Admin"].Value).Should().Be("Admin");
        // The override is exact text: its own "volunteer" is not rewritten, and neither is the argument.
        In("en", () => localizer["Dashboard_Welcome", "volunteer"].Value).Should().Be("Hi volunteer, volunteer");
    }

    [HumansFact]
    public void AMissingKeyStillRendersAsItself_UnlessOverridden()
    {
        var localizer = Shared(Terminology.Parse(Sample));

        var missing = In("en", () => localizer["volunteer"]);
        missing.ResourceNotFound.Should().BeTrue();
        missing.Value.Should().Be("volunteer");
        In("en", () => localizer["No_Such_Key"]).Value.Should().Be("Made up");
    }

    [HumansFact]
    public void FormatArgumentsAreNeverRewritten()
    {
        var camps = SectionDiscoveryExtensions.SectionResourceTypes()
            .Single(t => string.Equals(t.Name, "CampsResource", StringComparison.Ordinal));
        var localizer = new TerminologyStringLocalizerFactory(Stock, Kiezburn()).Create(camps);
        var stock = Stock.Create(camps);
        var withPlaceholder = stock.GetAllStrings(includeParentCultures: true)
            .First(s => s.Value.Contains("{0}", StringComparison.Ordinal)).Name;

        In("en", () => localizer[withPlaceholder, "Barrio volunteer"].Value).Should().Contain("Barrio volunteer");
    }

    [HumansFact]
    public void Unconfigured_TheStockFactoryIsLeftInPlace()
    {
        var services = new ServiceCollection().AddLogging().AddLocalization();

        var problem = services.AddTerminology(new ConfigurationBuilder().Build(), AppContext.BaseDirectory);

        problem.Should().BeNull();
        using var provider = services.BuildServiceProvider();
        provider.GetRequiredService<IStringLocalizerFactory>().Should().BeOfType<ResourceManagerStringLocalizerFactory>();
        provider.GetRequiredService<ITerminology>().Apply("volunteer").Should().Be("volunteer");
    }

    [HumansFact]
    public void Configured_EveryLocalizerGoesThroughTheTerminology()
    {
        var services = new ServiceCollection().AddLogging().AddLocalization();
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection([new("Branding:Terminology", "kiezburn")])
            .Build();

        var problem = services.AddTerminology(
            configuration, Path.Combine(RatchetTestRunner.LocateRepoRoot(), "src", "Humans.Web"));

        problem.Should().BeNull();
        using var provider = services.BuildServiceProvider();
        var localizer = provider.GetRequiredService<IStringLocalizer<SharedResource>>();
        In("en", () => localizer["Nav_Shifts"].Value).Should().Be("Co-create");
    }

    [HumansFact]
    public void AnUnknownOrUnsafeNameIsReportedAndChangesNothing()
    {
        var directory = Path.Combine(RatchetTestRunner.LocateRepoRoot(), "src", "Humans.Web", "Terminology");

        var unknown = Terminology.Load(directory, "nosuchfestival");
        unknown.Terminology.IsEmpty.Should().BeTrue();
        unknown.Problem.Should().Contain("nosuchfestival").And.Contain("kiezburn");

        Terminology.Load(directory, "../kiezburn").Problem.Should().Contain("lowercase letters");
        Terminology.Load(directory, null).Should().Be(new TerminologyLoad(Terminology.None, null));
    }

    [HumansTheory]
    [InlineData("""{ "en": { "terms": { "volunteer": """)]
    [InlineData("""{ "en": [] }""")]
    [InlineData("""{ "en": { "term": { "volunteer": "co-creator" } } }""")]
    [InlineData("""{ "en": { "terms": { "volunteer": 3 } } }""")]
    [InlineData("""{ "en": { "terms": { "volunteer": "" } } }""")]
    [InlineData("""{ "klingon-xx-yy": { "terms": { "volunteer": "co-creator" } } }""")]
    public void AMalformedFileIsReportedAndChangesNothing(string json)
    {
        var directory = Directory.CreateTempSubdirectory("terminology-test").FullName;
        try
        {
            File.WriteAllText(Path.Combine(directory, "broken.json"), json);

            var load = Terminology.Load(directory, "broken");

            load.Terminology.IsEmpty.Should().BeTrue();
            load.Problem.Should().StartWith("Branding:Terminology = \"broken\" is ignored");
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [HumansFact]
    public void TheShippedKiezburnFileResolvesItsWordsInEnglishAndGerman()
    {
        var terminology = Kiezburn();
        var shared = Shared(terminology);

        In("en", () => shared["Nav_Shifts"].Value).Should().Be("Co-create");
        In("en", () => shared["Nav_Events"].Value).Should().Be("Workshops");
        In("en", () => shared["Camp_Plural"].Value).Should().Be("Kieze");
        In("en", () => shared["Admin_PendingVolunteers"].Value).Should().Be("Pending Co-creators");
        In("en", () => shared["Application_SignificantContributionRequired"].Value)
            .Should().Be("Please describe your most significant contribution for a Verein member application.");
        In("en", () => terminology.Apply("Barrio Leads")).Should().Be("Kiez Leads");
        In("en", () => terminology.Apply("Asociados")).Should().Be("Verein members");
        In("en", () => terminology.Apply("Colaboradors")).Should().Be("Colaboradors");

        In("de", () => shared["Nav_Shifts"].Value).Should().Be("Mitgestalten");
        In("de", () => shared["Nav_Events"].Value).Should().Be("Workshops");
        In("de", () => shared["Camp_Plural"].Value).Should().Be("Kieze");
        In("de", () => shared["Admin_PendingVolunteers"].Value).Should().Be("Ausstehende Co-Creators");
        In("de", () => shared["Privacy_Legal_Consent"].Value).Should().Contain("freiwillig");
        In("de", () => terminology.Apply("Volunteers")).Should().Be("Co-Creators");
        In("de", () => terminology.Apply("Asociados")).Should().Be("Vereinsmitglieder");

        // The other shipped languages keep the stock words.
        In("es", () => shared["Camp_Plural"].Value).Should().Be("Barrios");
    }

    /// <summary>
    /// An override is free text, so nothing else notices when the key it names is renamed away or when it drops a
    /// placeholder the stock string carries.
    /// </summary>
    [HumansFact]
    public void EveryShippedOverrideNamesARealKeyAndKeepsItsPlaceholders()
    {
        var sets = new[] { typeof(SharedResource) }.Concat(SectionDiscoveryExtensions.SectionResourceTypes())
            .ToDictionary(t => t.Name, t => Stock.Create(t), StringComparer.Ordinal);
        var directory = Path.Combine(RatchetTestRunner.LocateRepoRoot(), "src", "Humans.Web", "Terminology");
        var problems = new List<string>();

        foreach (var file in Directory.EnumerateFiles(directory, "*.json"))
        {
            var name = Path.GetFileNameWithoutExtension(file);
            var load = Terminology.Load(directory, name);
            load.Problem.Should().BeNull();

            foreach (var culture in new[] { "en", "es", "de", "it", "fr", "ca", "nl" })
            {
                if (load.Terminology.For(CultureInfo.GetCultureInfo(culture)) is not { } terms)
                {
                    continue;
                }

                foreach (var key in terms.OverrideKeys)
                {
                    var colon = key.IndexOf(':', StringComparison.Ordinal);
                    var bare = colon < 0 ? key : key[(colon + 1)..];
                    var stock = sets
                        .Where(s => colon < 0 || string.Equals(s.Key, key[..colon], StringComparison.Ordinal))
                        .Select(s => In(culture, () => s.Value[bare]))
                        .Where(s => !s.ResourceNotFound)
                        .ToList();
                    if (stock.Count == 0)
                    {
                        problems.Add($"{name}/{culture}/{key}: no such resource key");
                        continue;
                    }

                    var replacement = terms.Override(colon < 0 ? "" : key[..colon], bare)!;
                    if (stock.Any(s => !Placeholders(s.Value).SetEquals(Placeholders(replacement))))
                    {
                        problems.Add($"{name}/{culture}/{key}: placeholders differ from the stock string");
                    }
                }
            }
        }

        problems.Should().BeEmpty();
    }

    private static HashSet<string> Placeholders(string text) =>
        Placeholder().Matches(text).Select(m => m.Value).ToHashSet(StringComparer.Ordinal);

    [GeneratedRegex(@"\{\d+[^{}]*\}", RegexOptions.NonBacktracking)]
    private static partial Regex Placeholder();
}
