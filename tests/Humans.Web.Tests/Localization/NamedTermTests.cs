using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using AwesomeAssertions;
using Humans.Base;
using Humans.Base.Extensions;
using Humans.Base.Interfaces;
using Humans.Base.Localization;
using Humans.Web.Extensions;
using Humans.Web.Localization;
using Humans.Web.Tests.Architecture.Ratchet;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace Humans.Web.Tests.Localization;

/// <summary>
/// Named terms (<c>{term:guide-entry}</c>) through the real localizers and the shipped resources: stock rendering is
/// unchanged, a deployment's forms are plain text, and the order of operations holds. See
/// <c>docs/features/global/deployment-terminology.md</c>.
/// </summary>
public class NamedTermTests
{
    private const string Payload = "\"><img src=x onerror=alert(1)>";

    private static readonly string[] Cultures = ["en", "es", "de", "it", "fr", "ca", "nl"];

    /// <summary>
    /// The texts of a sample of converted keys as they were before any of them carried a token, copied from the
    /// resx files of that commit, in the order of <see cref="Cultures"/>.
    /// </summary>
    private static readonly Dictionary<(string Set, string Key), string[]> BeforeConversion = new()
    {
        [("EventsResource", "Events_BrowseTitle")] =
        [
            "Browse Events",
            "Explorar eventos",
            "Veranstaltungen durchsuchen",
            "Sfoglia gli eventi",
            "Parcourir les événements",
            "Explora els esdeveniments",
            "Evenementen bekijken",
        ],
        [("EventsResource", "Events_ScheduleEmpty")] =
        [
            "You haven’t favourited any events yet. Browse the {0} to add events to your schedule.",
            "Aún no has marcado ningún evento como favorito. Explora la {0} para añadir eventos a tu agenda.",
            "Du hast noch keine Veranstaltungen favorisiert. Durchsuche {0}, um Veranstaltungen zu deinem Programm hinzuzufügen.",
            "Non hai ancora aggiunto eventi ai preferiti. Sfoglia la {0} per aggiungere eventi al tuo programma.",
            "Vous n'avez encore mis aucun événement en favori. Parcourez le {0} pour ajouter des événements à votre programme.",
            "Encara no has marcat cap esdeveniment com a preferit. Explora la {0} per afegir esdeveniments a la teva agenda.",
            "Je hebt nog geen evenementen als favoriet gemarkeerd. Bekijk de {0} om evenementen aan je programma toe te voegen.",
        ],
        [("EventsResource", "Events_SubmittedForReview")] =
        [
            "Event “{0}” submitted for review.",
            "Evento “{0}” enviado para revisión.",
            "Veranstaltung „{0}“ zur Prüfung eingereicht.",
            "Evento “{0}” inviato per la revisione.",
            "Événement « {0} » soumis à révision.",
            "L'esdeveniment “{0}” s'ha enviat per revisar.",
            "Evenement “{0}” is ter beoordeling ingediend.",
        ],
        [("EventsResource", "Events_Upload_DuplicateEventId")] =
        [
            "Event {0} appears more than once in the upload.",
            "El evento {0} aparece más de una vez en la carga.",
            "Event {0} kommt im Upload mehrfach vor.",
            "L'evento {0} compare più di una volta nel caricamento.",
            "L’événement {0} apparaît plusieurs fois dans le téléversement.",
            "L'esdeveniment {0} apareix més d'una vegada a la càrrega.",
            "Evenement {0} komt meer dan één keer voor in de upload.",
        ],
        [("EventsResource", "Events_Upload_DateRange")] =
        [
            "The event start and end must be within years 0001–9999 in both UTC and the event timezone.",
            "El inicio y el final del evento deben estar entre los años 0001 y 9999, tanto en UTC como en la zona horaria del evento.",
            "Beginn und Ende der Veranstaltung müssen sowohl in UTC als auch in der Veranstaltungszeitzone in den Jahren 0001 bis 9999 liegen.",
            "L’inizio e la fine dell’evento devono rientrare negli anni da 0001 a 9999, sia in UTC sia nel fuso orario dell’evento.",
            "Le début et la fin de l’événement doivent se situer entre les années 0001 et 9999, en UTC comme dans le fuseau horaire de l’événement.",
            "L’inici i el final de l’esdeveniment han d’estar entre els anys 0001 i 9999, tant en UTC com en la zona horària de l’esdeveniment.",
            "Het begin en einde van het evenement moeten binnen de jaren 0001–9999 vallen, zowel in UTC als in de tijdzone van het evenement.",
        ],
        [("EventsResource", "Events_Email_Approved_Subject")] =
        [
            "Your event has been approved",
            "Tu evento ha sido aprobado",
            "Deine Veranstaltung wurde freigegeben",
            "Il tuo evento è stato approvato",
            "Votre événement a été approuvé",
            "El teu esdeveniment ha estat aprovat",
            "Je evenement is goedgekeurd",
        ],
        [("SharedResource", "Nav_Events")] =
        [
            "Events",
            "Eventos",
            "Events",
            "Eventi",
            "Événements",
            "Esdeveniments",
            "Evenementen",
        ],
        [("SharedResource", "LinkPreview_Events_Description")] =
        [
            "Nobodies events: what's on and who's going.",
            "Eventos de Nobodies: qué hay y quién va.",
            "Events von Nobodies: was läuft und wer kommt.",
            "Eventi di Nobodies: cosa c'è e chi partecipa.",
            "Événements de Nobodies : au programme et qui vient.",
            "Esdeveniments de Nobodies: què hi ha i qui hi va.",
            "Evenementen van Nobodies: wat er te doen is en wie er gaat.",
        ],
        [("SharedResource", "Settings_TabEventGuide")] =
        [
            "Event Guide",
            "Guía de eventos",
            "Veranstaltungsguide",
            "Guida eventi",
            "Guide des événements",
            "Guia d'esdeveniments",
            "Evenementengids",
        ],
        [("SearchResource", "Search_GlobalHintEvents")] =
        [
            "Type at least 2 characters to search across humans, teams, camps, shifts, and events.",
            "Escribe al menos 2 caracteres para buscar entre humans, equipos, barrios, turnos y eventos.",
            "Gib mindestens 2 Zeichen ein, um Humans, Teams, Camps, Schichten und Veranstaltungen zu durchsuchen.",
            "Scrivi almeno 2 caratteri per cercare tra humans, team, camp, turni ed eventi.",
            "Tapez au moins 2 caractères pour rechercher parmi les humans, équipes, camps, quarts et événements.",
            "Escriu almenys 2 caràcters per cercar entre humans, equips, barris, torns i esdeveniments.",
            "Typ minstens 2 tekens om te zoeken in humans, teams, kampen, diensten en evenementen.",
        ],
        [("CampsResource", "Camps_Details_ManageEvents")] =
        [
            "Manage Events",
            "Gestionar eventos",
            "Veranstaltungen verwalten",
            "Gestisci eventi",
            "Gérer les événements",
            "Gestiona els esdeveniments",
            "Evenementen beheren",
        ],
        [("CalendarResource", "Calendar_IcalFeedHelp")] =
        [
            "Subscribe to your shifts and saved events in your calendar app:",
            "Suscríbete a tus turnos y eventos guardados en tu app de calendario:",
            "Abonniere deine Schichten und gespeicherten Events in deiner Kalender-App:",
            "Iscriviti ai tuoi turni ed eventi salvati nella tua app calendario:",
            "Abonne-toi à tes créneaux et événements enregistrés dans ton application de calendrier :",
            "Subscriu-te als teus torns i esdeveniments desats a la teva app de calendari:",
            "Abonneer je in je agenda-app op je diensten en opgeslagen evenementen:",
        ],
    };

    private static readonly ResourceManagerStringLocalizerFactory Stock =
        new(Options.Create(new LocalizationOptions()), NullLoggerFactory.Instance);

    private static readonly Regex Token = new(
        @"\{[Tt]erm:(?<name>[^{}|]*)(?:\|(?<form>[^{}]*))?\}", RegexOptions.ExplicitCapture, TimeSpan.FromSeconds(5));

    private static Terminology New(string json) => new(TerminologyWords.Parse(json), Stock);

    private static Terminology Unconfigured() => new(TerminologyWords.Empty, Stock);

    private static Terminology Named(string one, string other, string terms = "{}", string keys = "{}") => New(
        $$"""{ "en": { "terms": {{terms}}, "keys": {{keys}}, "named": { "guide-entry": { "one": {{Json(one)}}, "other": {{Json(other)}} } } } }""");

    private static string Json(string text) => System.Text.Json.JsonSerializer.Serialize(text);

    private static Terminology Kiezburn()
    {
        var load = Terminology.Load(
            Path.Combine(RatchetTestRunner.LocateRepoRoot(), "src", "Humans.Web", "Terminology"), "kiezburn");
        load.Problem.Should().BeNull();
        return new Terminology(load.Words, Stock);
    }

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

    private static IStringLocalizer Plain(Terminology terminology, string set = "EventsResource") =>
        new TerminologyStringLocalizerFactory(Stock, terminology).Create(Set(set));

    private static IHtmlLocalizer Html(Terminology terminology, string set = "EventsResource") =>
        new TerminologyHtmlLocalizerFactory(Stock, terminology).Create(Set(set));

    private static string Render(LocalizedHtmlString html)
    {
        using var writer = new StringWriter();
        html.WriteTo(writer, HtmlEncoder.Default);
        return writer.ToString();
    }

    [HumansFact]
    public void WithNoTerminology_AConvertedTextRendersExactlyAsItDidBefore_InEveryCulture()
    {
        Cultures.Should().BeEquivalentTo(CultureCatalog.SupportedCultureCodes, "the table below has one text per supported culture");
        var terminology = Unconfigured();
        var checkedTokens = 0;

        foreach (var ((set, key), before) in BeforeConversion)
        {
            for (var i = 0; i < Cultures.Length; i++)
            {
                var culture = Cultures[i];
                var raw = In(culture, () => Stock.Create(Set(set))[key].Value);
                checkedTokens += Token.Count(raw);

                In(culture, () => Plain(terminology, set)[key].Value).Should().Be(before[i], $"{set}:{key} in {culture}");
                // The HTML localizer too: a stock form is never run through an encoder.
                In(culture, () => Html(terminology, set)[key].Value).Should().Be(before[i], $"{set}:{key} in {culture} (HTML)");
                In(culture, () => terminology.Text(culture, $"{set}:{key}")).Should().Be(before[i]);
                In(culture, () => terminology.StockText(culture, $"{set}:{key}")).Should().Be(before[i]);
                if (before[i].Contains("{0}", StringComparison.Ordinal))
                {
                    In(culture, () => Plain(terminology, set)[key, "Tea <b>"].Value)
                        .Should().Be(string.Format(CultureInfo.InvariantCulture, before[i], "Tea <b>"));
                }
            }
        }

        checkedTokens.Should().BeGreaterThan(60, "the sample must be of texts that carry a token, or it proves nothing");
    }

    [HumansFact]
    public void WithNoTerminology_ALiteralGetsItsStockWord_AndPlainTextIsReturnedAsIs()
    {
        ITerminology terminology = Unconfigured();
        const string plain = "Nothing to rename here";

        In("en", () => terminology.Apply("Moderate {Term:guide-entry|other}")).Should().Be("Moderate Events");
        In("de", () => terminology.Apply("{Term:guide-entry} Categories")).Should().Be("Veranstaltung Categories");
        In("en", () => terminology.Apply(plain)).Should().BeSameAs(plain);
        // What Html.Terms does in a host that registers no terminology (a section's view tests).
        In("en", () => ((Microsoft.AspNetCore.Http.HttpContext?)null).Terms("Edit {Term:guide-entry}")).Should().Be("Edit Event");
    }

    [HumansFact]
    public void ADeploymentsFormsReplaceTheStockOnes_InTheFormAndCaseEachTextAsksFor()
    {
        var localizer = Plain(Named("workshop", "workshops"));

        In("en", () => localizer["Events_BrowseTitle"].Value).Should().Be("Browse Workshops");
        In("en", () => localizer["Events_NoEventsFound"].Value).Should().Be("No workshops found. Try adjusting your filters.");
        In("en", () => localizer["Events_Submission_EditTitle"].Value).Should().Be("Edit Workshop");
        In("en", () => localizer["Events_SubmittedForReview", "Tea"].Value).Should().Be("Workshop “Tea” submitted for review.");
        // The festival is not the guide entry.
        In("en", () => localizer["Events_Upload_DateRange"].Value)
            .Should().Be("The workshop start and end must be within years 0001–9999 in both UTC and the event timezone.");
        // Another language keeps its stock forms.
        In("es", () => localizer["Events_BrowseTitle"].Value).Should().Be("Explorar eventos");
    }

    [HumansFact]
    public void OrderOfOperations_AnOverrideWins_ThenTokens_ThenWordRulesOnTheRest()
    {
        var terminology = Named(
            "camp session", "camp sessions",
            terms: """{ "camp": "Kiez", "sessions": "blocks", "browse": "see", "sessions at": "never" }""",
            keys: """{ "Events_CardTitle": "Programme" }""");
        var localizer = Plain(terminology);

        // The override is exact text: neither the term nor a word rule touches it.
        In("en", () => localizer["Events_CardTitle"].Value).Should().Be("Programme");
        // Tokens first, then word rules on the text around them. The form a token produced is exempt: "camp" and
        // "sessions" inside it stay, and a phrase rule ("sessions at") cannot start in it and reach out.
        In("en", () => localizer["Events_BrowseTitle"].Value).Should().Be("See Camp sessions");
        In("en", () => terminology.Apply("No camp {term:guide-entry|other} at this camp"))
            .Should().Be("No Kiez camp sessions at this Kiez");
    }

    [HumansFact]
    public void AWordRuleDoesNotRenameANamedTerm_StockFormIncluded()
    {
        var terminology = New("""{ "en": { "terms": { "events": "gatherings", "event": "gathering" } } }""");

        // The term is renamed by defining it, not by a rule on its stock word, which also means the festival.
        In("en", () => Plain(terminology)["Events_BrowseTitle"].Value).Should().Be("Browse Events");
        In("en", () => Plain(terminology)["Events_Upload_DateRange"].Value)
            .Should().Be("The event start and end must be within years 0001–9999 in both UTC and the gathering timezone.");
    }

    [HumansFact]
    public void ThePlainLocalizerReturnsAFormVerbatim_ForRazorToEncode()
    {
        var value = In("en", () => Plain(Named(Payload, Payload))["Events_BrowseTitle"].Value);

        value.Should().Be("Browse " + Payload);
        HtmlEncoder.Default.Encode(value).Should().NotContain("<img").And.NotContain("\">");
        In("en", () => Named(Payload, Payload).Apply("Edit {Term:guide-entry}")).Should().Be("Edit " + Payload);
    }

    [HumansFact]
    public void TheHtmlLocalizerEmitsAFormEncoded()
    {
        var localizer = Html(Named(Payload, Payload));

        var plain = Render(In("en", () => localizer["Events_BrowseTitle"]));
        var formatted = Render(In("en", () => localizer["Events_SubmittedForReview", "<b>Tea</b>"]));
        var raw = In("en", () => localizer["Events_ScheduleEmptyLink"].Value);

        foreach (var html in new[] { plain, formatted, raw })
            html.Should().NotContain("<img").And.NotContain("\">").And.Contain("&lt;img src=x onerror=alert(1)&gt;");
        formatted.Should().Contain("&lt;b&gt;Tea&lt;/b&gt;");
    }

    [HumansFact]
    public void ATextThatCarriesMarkupGetsItsFormsEncoded_WhicheverLocalizerReadsIt_AndASubjectStaysPlainText()
    {
        var terminology = Named(Payload, Payload);

        In("en", () => Stock.Create(Set("EventsResource"))["Events_Email_Approved_Body"].Value)
            .Should().Contain("<strong>").And.Contain("{term:guide-entry}");
        foreach (var value in new[]
                 {
                     In("en", () => Plain(terminology)["Events_Email_Approved_Body"].Value),
                     In("en", () => Html(terminology)["Events_Email_Approved_Body"].Value),
                 })
        {
            value.Should().Contain("<strong>", "the stock markup is trusted and kept")
                .And.NotContain("<img").And.Contain("&lt;img");
        }

        In("en", () => Plain(terminology)["Events_Email_Approved_Subject"].Value).Should().Be($"Your {Payload} has been approved");
    }

    [HumansFact]
    public void BracesInAFormCannotBreakTheFormattingOfATextItLandsIn()
    {
        var localizer = Plain(Named("work{0}shop {", "work}shops"));

        In("en", () => localizer["Events_SubmittedForReview", "Tea"].Value).Should().Be("Work0shop  “Tea” submitted for review.");
        In("en", () => localizer["Events_BrowseTitle"].Value).Should().Be("Browse Workshops");
    }

    [HumansFact]
    public void AnEditLayersOverTheShippedTerm_AndAnEmptyOneBringsTheStockWordBack()
    {
        var terminology = Kiezburn();
        var localizer = Plain(terminology);
        In("en", () => localizer["Events_BrowseTitle"].Value).Should().Be("Browse Workshops");

        terminology.SetEdits(TerminologyWords.Parse(
            """{ "en": { "named": { "guide-entry": { "one": "session", "other": "sessions" } } } }"""));
        In("en", () => localizer["Events_BrowseTitle"].Value).Should().Be("Browse Sessions");
        In("de", () => localizer["Events_BrowseTitle"].Value).Should().Be("Workshops durchsuchen");

        terminology.SetEdits(TerminologyWords.Parse("""{ "en": { "named": { "guide-entry": {} } } }"""));
        In("en", () => localizer["Events_BrowseTitle"].Value).Should().Be("Browse Events");
    }

    [HumansFact]
    public void TheShippedKiezburnFileSaysWorkshop_WhereverTheGuideEntryIsMeant()
    {
        var terminology = Kiezburn();
        var (events, shared) = (Plain(terminology), Plain(terminology, "SharedResource"));

        In("en", () => shared["Nav_Events"].Value).Should().Be("Workshops");
        In("en", () => shared["Nav_Events_Browse"].Value).Should().Be("Browse Workshops");
        In("en", () => shared["Settings_TabEventGuide"].Value).Should().Be("Workshop Guide");
        In("en", () => events["Events_AddBarrioEvent"].Value).Should().Be("Add Kiez workshop");
        In("en", () => events["Events_Submission_SubmitTitle"].Value).Should().Be("Submit a Workshop");
        In("en", () => events["Events_Email_Approved_Body", "Ana", "Tea"].Value)
            .Should().Be("<p>Hi Ana,</p><p>Your workshop <strong>Tea</strong> has been approved and will appear in the workshop guide.</p>");
        In("en", () => Plain(terminology, "SearchResource")["Search_FilterEvents"].Value).Should().Be("Workshops");
        In("en", () => Plain(terminology, "CampsResource")["Camps_Details_ManageEvents"].Value).Should().Be("Manage Workshops");
        In("en", () => terminology.Apply("Moderate {Term:guide-entry|other}")).Should().Be("Moderate Workshops");
        In("en", () => terminology.Apply("No camp {term:guide-entry|other} submitted yet.")).Should().Be("No Kiez workshops submitted yet.");
        // The festival keeps its word.
        In("en", () => Plain(terminology, "ShiftsResource")["Shifts_GetInvolved_Intro"].Value).Should().StartWith("The event runs on human power.");

        In("de", () => shared["Nav_Events"].Value).Should().Be("Workshops");
        In("de", () => shared["Nav_Events_Browse"].Value).Should().Be("Workshops durchsuchen");
        In("de", () => events["Events_AddBarrioEvent"].Value).Should().Be("Kiez-Workshop hinzufügen");
        In("de", () => events["Events_Upload_DuplicateEventId", "7"].Value).Should().Be("Workshop 7 kommt im Upload mehrfach vor.");
        In("de", () => events["Events_SubmittedForReview", "Tee"].Value).Should().Be("Workshop „Tee“ zur Prüfung eingereicht.");
        // Gender agreement is still an override's job ...
        In("de", () => events["Events_WithdrawConfirm"].Value).Should().Be("Diesen Workshop zurückziehen?");
        // ... and a text that carries markup cannot be overridden, so the German email bodies carry no token.
        In("de", () => events["Events_Email_Approved_Body", "Ana", "Tee"].Value).Should().Contain("Deine Veranstaltung <strong>Tee</strong>");

        // The other shipped languages keep the stock word.
        In("es", () => shared["Nav_Events"].Value).Should().Be("Eventos");
    }

    [HumansFact]
    public void TextThatIsNotAResourceString_CannotFillTheCache_OrCrowdTheResourceTextsOut()
    {
        var terminology = New("""{ "en": { "terms": { "volunteer": "co-creator" } } }""");
        var terms = terminology.Terms(CultureInfo.GetCultureInfo("en"));

        // Flash messages: every one different, none asked for again.
        for (var i = 0; i < (CultureTerms.TextCacheLimit * 5) + 7; i++)
            terms.ReplaceText($"Volunteer {i} signed up").Should().Be($"Co-creator {i} signed up");

        terms.TextCacheCount.Should().BeInRange(1, CultureTerms.TextCacheLimit);
        // A literal a page renders on every request is cached again after the flood ...
        var first = terms.ReplaceText("Visible to volunteers {term:guide-entry}");
        terms.ReplaceText("Visible to volunteers {term:guide-entry}").Should().BeSameAs(first);
        // ... and the resource texts have a cache of their own, which the flood never touched.
        var resource = In("en", () => Plain(terminology, "SharedResource")["Nav_Shifts"].Value);
        resource.Should().Be("Co-creator");
        In("en", () => Plain(terminology, "SharedResource")["Nav_Shifts"].Value).Should().BeSameAs(resource);

        // With nothing configured, text without a token is not cached at all.
        var stock = Unconfigured().Terms(CultureInfo.GetCultureInfo("en"));
        for (var i = 0; i < 100; i++)
            stock.ReplaceText($"Volunteer {i} signed up");
        stock.TextCacheCount.Should().Be(0);
    }

    /// <summary>
    /// A token that names no term renders as its name and one with a mistyped form silently gets the singular, so
    /// both are caught here, in every resx of every culture and in every literal.
    /// </summary>
    [HumansFact]
    public void EveryTokenInEveryShippedTextNamesAKnownTermAndAKnownForm()
    {
        var root = RatchetTestRunner.LocateRepoRoot();
        var knownForms = NamedTerms.Names.ToDictionary(
            name => name,
            name => Cultures.SelectMany(c => NamedTerms.Stock(CultureInfo.GetCultureInfo(c))[name].Keys).ToHashSet(StringComparer.Ordinal),
            StringComparer.Ordinal);
        var stray = new Regex(@"\{\s*term\b", RegexOptions.IgnoreCase, TimeSpan.FromSeconds(5));
        var problems = new List<string>();
        var tokens = 0;

        void Check(string where, string text, string? culture)
        {
            foreach (Match token in Token.Matches(text))
            {
                tokens++;
                var name = token.Groups["name"].Value;
                var form = token.Groups["form"].Success ? token.Groups["form"].Value : NamedTerms.One;
                if (!knownForms.TryGetValue(name, out var forms))
                    problems.Add($"{where}: {token.Value} names no known term");
                else if (!forms.Contains(form))
                    problems.Add($"{where}: {token.Value} asks for a form no language defines");
                else if (culture is not null
                         && NamedTerms.Form(NamedTerms.Stock(CultureInfo.GetCultureInfo(culture))[name], form) is null)
                    problems.Add($"{where}: {token.Value} has no form to fall back to in {culture}");
            }

            // Resource texts only: in code, "{ term" is an object initializer.
            if (culture is not null && stray.IsMatch(Token.Replace(text, "")))
                problems.Add($"{where}: a malformed token (write {{term:name}} or {{term:name|form}})");
        }

        foreach (var file in Sources(root, "*.resx").Where(f => !Path.GetFileName(f).StartsWith("TermsResource", StringComparison.Ordinal)))
        {
            var parts = Path.GetFileNameWithoutExtension(file).Split('.');
            var culture = parts.Length > 1 ? parts[^1] : "en";
            foreach (var data in XDocument.Load(file).Root!.Elements("data"))
                Check($"{Path.GetFileName(file)}/{data.Attribute("name")!.Value}", data.Element("value")?.Value ?? "", culture);
        }

        foreach (var file in Sources(root, "*.cshtml").Concat(Sources(root, "*.cs")))
        {
            var lines = File.ReadAllLines(file);
            for (var i = 0; i < lines.Length; i++)
            {
                if (lines[i].Contains("erm:", StringComparison.Ordinal) && !lines[i].TrimStart().StartsWith("//", StringComparison.Ordinal))
                    Check($"{Path.GetRelativePath(root, file)}:{i + 1}", lines[i], culture: null);
            }
        }

        problems.Should().BeEmpty();
        tokens.Should().BeGreaterThan(300, "an empty sweep is a broken sweep, not a clean bill of health");
    }

    /// <summary>
    /// A service that reads a resource set through its own <c>ResourceManager</c> bypasses the localizers, and with
    /// them the token resolver: a key it reads must not carry a token.
    /// </summary>
    [HumansFact]
    public void NoTextReadPastTheLocalizersCarriesAToken()
    {
        var root = RatchetTestRunner.LocateRepoRoot();
        var resx = Sources(root, "*Resource.resx").ToDictionary(f => Path.GetFileNameWithoutExtension(f), f => f, StringComparer.Ordinal);
        var direct = new Regex(@"ResourceManager\b[^;]*\btypeof\((?<set>\w+Resource)\)", RegexOptions.ExplicitCapture, TimeSpan.FromSeconds(5));
        var literal = new Regex(@"""(?<key>[A-Za-z][A-Za-z0-9_]+)""", RegexOptions.ExplicitCapture, TimeSpan.FromSeconds(5));
        var problems = new List<string>();
        var readers = 0;

        foreach (var file in Sources(root, "*.cs"))
        {
            var code = File.ReadAllText(file);
            foreach (var set in direct.Matches(code).Select(m => m.Groups["set"].Value).Distinct(StringComparer.Ordinal))
            {
                readers++;
                if (!resx.TryGetValue(set, out var path))
                    continue;

                var tokenised = XDocument.Load(path).Root!.Elements("data")
                    .Where(d => NamedTerms.HasToken(d.Element("value")?.Value ?? ""))
                    .Select(d => d.Attribute("name")!.Value)
                    .ToHashSet(StringComparer.Ordinal);
                problems.AddRange(literal.Matches(code).Select(m => m.Groups["key"].Value).Where(tokenised.Contains)
                    .Select(key => $"{Path.GetRelativePath(root, file)} reads {set}:{key} through a ResourceManager"));
            }
        }

        problems.Should().BeEmpty("read a text that carries a named term through IStringLocalizer, which resolves it");
        readers.Should().BeGreaterThan(10, "an empty sweep is a broken sweep, not a clean bill of health");
    }

    private static IEnumerable<string> Sources(string root, string pattern)
    {
        var separator = Path.DirectorySeparatorChar;
        return Directory
            .EnumerateFiles(Path.Combine(root, "src"), pattern, SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{separator}obj{separator}", StringComparison.Ordinal)
                        && !f.Contains($"{separator}bin{separator}", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal);
    }
}
