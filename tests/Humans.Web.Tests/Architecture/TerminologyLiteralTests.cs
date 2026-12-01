using System.Reflection;
using System.Text.RegularExpressions;
using AwesomeAssertions;
using Humans.Web.Extensions;
using Humans.Web.Tests.Architecture.Ratchet;
using Xunit;

namespace Humans.Web.Tests.Architecture;

/// <summary>
/// A deployment renames a few domain words (<c>docs/features/global/deployment-terminology.md</c>). Resx strings are
/// renamed on their way out; a literal is not, unless it is written <c>@Html.Terms("…")</c> or sits where a
/// rendering seam applies the terminology. This scans the views and the section registrations for a literal that
/// does neither, so the stock word cannot come back beside the deployment's.
/// </summary>
/// <remarks>
/// A text scan, not a Razor parser: it reads display attributes, string literals and markup text, and skips what is
/// plainly code (routes, comparisons, member access). A false positive is fixed by wrapping the literal or, when it
/// truly must keep the stock word, by an entry in <see cref="Allowed"/> that says why.
/// </remarks>
public class TerminologyLiteralTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    // "camp" is the stock synonym of "barrio". "event" is only the Events guide's word inside that section: anywhere
    // else it is the festival, which no deployment renames. Inside the section the guide entry is a named term, so
    // a literal there names it with {term:guide-entry}: the stock word fails even inside Html.Terms("…"), where no
    // word rule could tell it from the festival.
    // "set-up" is the build phase; Kiez Burn calls it build. "voluntell" is a coordinator's assigning.
    private const string Families = "volunteer(?:s|ing)?|barrios?|asociados?|colaborador(?:es)?|camps?|set-ups?|voluntell(?:s|ing)?|voluntold";
    private const string EventsGuide = "events?";

    // The members of an enum that name the membership words (MembershipTier.Colaborador, SystemTeamType.Asociados).
    private static readonly Regex EnumMemberWord = Rx(@"^(?:volunteers?|asociados?|colaborador(?:es|s)?)$", RegexOptions.IgnoreCase);
    private const string EventsSection = "Humans.Events";

    private static readonly Regex TermsLiteral = Rx(@"\bTerms\(\s*""(?<text>(?:[^""\\\n]|\\.)*)""");
    private static readonly Regex GuideEntryWord = Rx(@"(?<![\w.])(?:" + EventsGuide + @")(?!\w|\.\w)", RegexOptions.IgnoreCase);

    /// <summary>Views that are not a deployment's product surface, so their wording is nobody's terminology.</summary>
    private static readonly (string PathPart, string Why)[] SkippedViews =
    [
        ("/Humans.Tour/", "the public tour describes the stock product, Nobodies Collective's words included"),
        ("/Views/Branding/", "a deployment's own copy of a page is already written in its own words"),
        ("/Humans.Debug/", "developer pages: the widget and colour galleries print sample and reference text"),
        ("/Humans.Development/", "development-only seeding and persona pages"),
        ("Gallery/", "a section's widget-gallery card: developer reference text"),
    ];

    /// <summary>Literals that keep the stock word on purpose: (file suffix, text inside the literal, why).</summary>
    private static readonly (string File, string Text, string Why)[] Allowed =
    [
        ("Camps/Views/CampAdmin/Index.cshtml", "Camp Lead",
            "the stored names of the two seeded camp roles, shown as every other page shows them"),
        ("Camps/Views/CampAdmin/RoleForm.cshtml", "barrios-{year}-{slug}",
            "the literal shape of a Google group address"),
        ("Consent/Views/Shared/_LegalDocumentFormFields.cshtml", "Volunteer/",
            "an example folder path in the legal-documents repository"),
        ("Events/Views/EventsDashboard/Index.cshtml", "No event settings configured.",
            "the festival's settings, not a guide entry"),
        ("Events/Views/Shared/_GuideSettingsForm.cshtml", "Select event edition",
            "the festival edition, not a guide entry"),
    ];

    /// <summary>
    /// Where a <c>Section.cs</c> literal is rendered through the terminology, or is not display text at all.
    /// </summary>
    private static readonly (Regex Line, string Why)[] SectionLiteralHomes =
    [
        (Rx(@"\bOf\(|\bRoles\s*=\s*\[|\bSectionName\s*="), "access matrix: AccessMatrix/Default.cshtml applies the terminology"),
        (Rx(@"^\s*\[?new\("""), "admin nav group or item, or member nav item: applied where the nav renders"),
        (Rx(@"\bnew AdminTile\("), "dashboard tile: AdminSummaryViewComponent applies the terminology"),
        (Rx(@"^\s*new\(\w+Roles\.\w+,"), "a role's title: role names stay as the access pill and the audit log spell them"),
        (Rx(@"^\s*new\(\w+Key,\s*(SectionName|""\w+""),\s*$"), "a data migration's section name: a section's name, not a word"),
        (Rx(@"\bKey\s*=|\bQueueKey\b|\bPathSegments\b|sentinelTable:|FromEmbeddedMarkdown\(|new SettingsTab\("),
            "a key, slug or table name, never shown"),
    ];

    /// <summary>The seams the scan trusts: each file must still pass its text through the terminology.</summary>
    private static readonly (string File, string Marker)[] Seams =
    [
        ("src/Humans.Web/ViewComponents/AdminNavItems.cs", "context.Terms(item.Label)"),
        ("src/Humans.Web/ViewComponents/AdminNavItems.cs", "group.DisplayLabel("),
        ("src/Humans.Web/Views/Shared/Components/AdminSidebar/Default.cshtml", "@group.DisplayLabel"),
        ("src/Humans.Base/ViewComponents/AdminBreadcrumbViewComponent.cs", "HttpContext.Terms(location.Item.Label)"),
        ("src/Humans.Web/ViewComponents/AdminSummaryViewComponent.cs", "HttpContext.Terms(tile.Label)"),
        ("src/Humans.Base/ViewComponents/TempDataAlertsViewComponent.cs", "HttpContext.Terms(success)"),
        ("src/Humans.Base/Views/Shared/Components/AccessMatrix/Default.cshtml", "@Html.Terms(feature.Name)"),
        ("src/Humans.Base/Views/Shared/Components/AccessMatrix/Default.cshtml", "@Html.Terms(role)"),
        ("src/Humans.Base/Views/Shared/Components/SectionNav/Default.cshtml", "Html.Terms(text.Value)"),
        ("src/Humans.Web/Views/About/Staff.cshtml", "@Html.Terms(roleSection.Blurb)"),
        ("src/Sections/Humans.Auth/Views/SystemRoles/AddRole.cshtml", "@Html.Terms(role.Blurb)"),
        ("src/Sections/Humans.Debug/Views/DataMigrations/Index.cshtml", "@Html.Terms(migration.Title)"),
        ("src/Sections/Humans.Debug/Views/DataMigrations/Index.cshtml", "@Html.Terms(migration.Retires)"),
    ];

    [HumansFact]
    public void Views_PassReplaceableWordsThroughTerminology()
    {
        var root = RatchetTestRunner.LocateRepoRoot();
        var views = SourceFiles(root, "*.cshtml").ToList();
        views.Should().NotBeEmpty("an empty sweep is a broken sweep, not a clean bill of health");

        var failures = new List<string>();
        var allowedSeen = new HashSet<int>();
        foreach (var path in views)
        {
            var relative = Relative(root, path);
            if (SkippedViews.Any(s => relative.Contains(s.PathPart, StringComparison.Ordinal)))
                continue;

            var inEvents = relative.Contains($"/{EventsSection}/", StringComparison.Ordinal);
            var razor = File.ReadAllText(path);
            foreach (var hit in Scan(razor, Words(inEvents)).Concat(inEvents ? StockWordForTheGuideEntry(razor) : []))
            {
                var allowed = Array.FindIndex(Allowed, a =>
                    relative.EndsWith(a.File, StringComparison.Ordinal) && hit.Text.Contains(a.Text, StringComparison.Ordinal));
                if (allowed >= 0)
                    allowedSeen.Add(allowed);
                else
                    failures.Add($"{relative}:{hit.Line}: \"{hit.Text}\"");
            }
        }

        failures.Should().BeEmpty(
            "a literal that names a replaceable word must be written @Html.Terms(\"…\") (or come from resx) so a "
            + "deployment's terminology reaches it, and in the Events section the guide entry is written "
            + "{term:guide-entry} / {term:guide-entry|other} inside it:"
            + Environment.NewLine + string.Join(Environment.NewLine, failures));

        var stale = Allowed.Where((_, i) => !allowedSeen.Contains(i)).Select(a => $"{a.File}: \"{a.Text}\"").ToList();
        stale.Should().BeEmpty("an allowlist entry that no longer matches anything must be removed");
    }

    /// <summary>
    /// An enum value prints as its member name, and a member name is a literal no localizer or terminology ever sees:
    /// <c>@Model.MembershipTier</c> shows "Colaborador" under a deployment that calls it something else. A value of
    /// such an enum is shown through <c>EnumDisplay</c> (a resx key, so the words reach it) or, on an admin page,
    /// <c>Html.Terms(value.ToString())</c>.
    /// </summary>
    [HumansFact]
    public void Views_ShowAMembershipEnumThroughEnumDisplay()
    {
        var root = RatchetTestRunner.LocateRepoRoot();
        // A section's Contracts leaf project holds the enums other sections show (MembershipTier).
        var assemblies = new Dictionary<string, Assembly>(StringComparer.Ordinal);
        void Visit(Assembly assembly)
        {
            if (!assemblies.TryAdd(assembly.GetName().Name!, assembly))
                return;
            foreach (var reference in assembly.GetReferencedAssemblies()
                         .Where(name => name.Name?.StartsWith("Humans.", StringComparison.Ordinal) == true))
                Visit(Assembly.Load(reference));
        }

        foreach (var assembly in SectionDiscoveryExtensions.SectionAssemblies().Concat([typeof(Humans.Base.SharedResource).Assembly]))
            Visit(assembly);
        var types = assemblies.Values.SelectMany(assembly => assembly.GetTypes()).ToList();
        var enums = types
            .Where(type => type.IsEnum && Enum.GetNames(type).Any(name => EnumMemberWord.IsMatch(name)))
            .ToList();
        enums.Select(type => type.Name).Should().Contain("MembershipTier", "an empty sweep is a broken sweep");

        var properties = types
            .SelectMany(type => type.GetProperties(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance))
            .Where(property => enums.Contains(Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType))
            .Select(property => property.Name)
            .Where(name => !string.Equals(name, "Body", StringComparison.Ordinal)) // also the text of an email and a notification
            .Distinct(StringComparer.Ordinal)
            .ToList();
        properties.Should().Contain("MembershipTier");

        var failures = new List<string>();
        foreach (var path in SourceFiles(root, "*.cshtml"))
        {
            var relative = Relative(root, path);
            if (SkippedViews.Any(s => relative.Contains(s.PathPart, StringComparison.Ordinal)))
                continue;

            failures.AddRange(RawEnumPrints(File.ReadAllText(path), properties, enums.Select(type => type.Name))
                .Select(hit => $"{relative}:{hit.Line}: {hit.Text}"));
        }

        failures.Should().BeEmpty(
            "an enum whose member names a replaceable word must be shown through EnumDisplay (or Html.Terms on an "
            + "admin page), never as its member name:" + Environment.NewLine + string.Join(Environment.NewLine, failures));
    }

    [HumansFact]
    public void SectionRegistrations_UseReplaceableWordsOnlyInSeams()
    {
        var root = RatchetTestRunner.LocateRepoRoot();
        var words = Words(eventsGuide: false);
        var literal = Rx(@"""(?<text>(?:[^""\\\n]|\\.)*)""");
        var roleStart = Rx(@"^\s*new\(\w+Roles\.\w+,");
        var migrationStart = Rx(@"^\s*new\(\w+Key,\s*(SectionName|""\w+""),\s*$");
        var registrations = SourceFiles(root, "Section.cs").ToList();
        registrations.Should().NotBeEmpty("an empty sweep is a broken sweep, not a clean bill of health");

        var failures = new List<string>();
        foreach (var path in registrations)
        {
            var lines = File.ReadAllLines(path);
            for (var i = 0; i < lines.Length; i++)
            {
                var line = lines[i];
                if (line.TrimStart().StartsWith("//", StringComparison.Ordinal)
                    || !literal.Matches(line).Any(m => words.IsMatch(m.Groups["text"].Value)))
                {
                    continue;
                }

                // A role's blurb is the line under its title; the Staff page applies the terminology to it.
                var isBlurb = line.TrimStart().StartsWith('"') && i > 0 && roleStart.IsMatch(lines[i - 1]);
                // A data migration's title and retires lines follow its key; Debug's DataMigrations page applies the terminology.
                isBlurb |= line.TrimStart().StartsWith('"')
                    && Enumerable.Range(1, 2).Any(back => i >= back && migrationStart.IsMatch(lines[i - back]));
                if (!isBlurb && !SectionLiteralHomes.Any(home => home.Line.IsMatch(line)))
                    failures.Add($"{Relative(root, path)}:{i + 1}: {line.Trim()}");
            }

            // The Events section's own labels and blurbs: display text (it has a space) names the guide entry with
            // the token. A role's title stays as the access pill spells it; a key or a controller name has no space.
            if (Relative(root, path).Contains($"/{EventsSection}/", StringComparison.Ordinal))
            {
                for (var i = 0; i < lines.Length; i++)
                {
                    if (lines[i].TrimStart().StartsWith("//", StringComparison.Ordinal) || roleStart.IsMatch(lines[i]))
                        continue;

                    failures.AddRange(literal.Matches(lines[i])
                        .Select(m => m.Groups["text"].Value)
                        .Where(text => text.Contains(' ', StringComparison.Ordinal) && GuideEntryWord.IsMatch(text))
                        .Select(text => $"{Relative(root, path)}:{i + 1}: \"{text}\" (write {{term:guide-entry}})"));
                }
            }
        }

        failures.Should().BeEmpty(
            "a Section.cs literal that names a replaceable word must sit where a seam applies the terminology "
            + "(see SectionLiteralHomes):" + Environment.NewLine + string.Join(Environment.NewLine, failures));
    }

    [HumansFact]
    public void Seams_ApplyTheTerminology()
    {
        var root = RatchetTestRunner.LocateRepoRoot();
        var missing = Seams
            .Where(seam => !File.ReadAllText(Path.Combine(root, seam.File)).Contains(seam.Marker, StringComparison.Ordinal))
            .Select(seam => $"{seam.File}: {seam.Marker}")
            .ToList();

        missing.Should().BeEmpty("the scans above trust these seams to rename the literals that flow through them");
    }

    [HumansTheory]
    [InlineData("<label>Visible to volunteers</label>")]
    [InlineData("<p>\n    See which barrios are missing roles.\n</p>")]
    [InlineData("<page-header title=\"Camp roles\" />")]
    [InlineData("<a title=\"@(isEdit ? \"Edit camp role\" : \"Add camp role\")\">x</a>")]
    [InlineData("@{\n    ViewData[\"Title\"] = \"Barrio role compliance\";\n}")]
    [InlineData("@{ var t = TableModel.For(rows).Column(\"Camp\", r => r.Name); }")]
    [InlineData("<script>var o = { text: 'Confirmed volunteers' };</script>")]
    [InlineData("<option value=\"Asociado\">Asociado</option>")]
    public void Scan_SeesALiteral(string razor) =>
        Scan(razor, Words(eventsGuide: false)).Should().NotBeEmpty();

    [HumansTheory]
    [InlineData("<label>@Html.Terms(\"Visible to volunteers\")</label>")]
    [InlineData("<page-header title=\"@Html.Terms(\"Camp roles\")\" />")]
    [InlineData("<h1>@Localizer[\"Camps_Title\"]</h1>")]
    [InlineData("@* a volunteer note *@<p>Hello</p>")]
    [InlineData("<a asp-controller=\"Camp\" asp-action=\"Index\" class=\"camp-card\">@Model.Name</a>")]
    [InlineData("@foreach (var camp in Model.Camps)\n{\n    <span>@camp.Name</span>\n}")]
    [InlineData("@if (item.MembershipTier != MembershipTier.Volunteer) { <b>x</b> }")]
    [InlineData("<option selected=\"@(Model.FilterTier == \"Volunteer\" ? \"selected\" : null)\">x</option>")]
    [InlineData("@{ var url = Url.Action(\"Details\", \"Camp\", new { slug }); }")]
    [InlineData("<script>document.querySelector('.volunteer-results');</script>")]
    [InlineData("<p>The event starts on Monday.</p>")]
    public void Scan_IgnoresCodeOrWrappedText(string razor) =>
        Scan(razor, Words(eventsGuide: false)).Should().BeEmpty();

    [HumansTheory]
    [InlineData("<page-header title=\"@Html.Terms(\"Moderate Events\")\" />")]
    [InlineData("<p>@Html.Terms(\"No events in this category.\")</p>")]
    [InlineData("@{ ViewData[\"Title\"] = Html.Terms(\"Edit Event\"); }")]
    [InlineData("<label>@Html.Terms(\"All day event\")</label>")]
    public void EventsSection_WrappedStockWord_Fails(string razor) =>
        StockWordForTheGuideEntry(razor).Should().NotBeEmpty();

    [HumansTheory]
    [InlineData("<page-header title=\"@Html.Terms(\"Moderate {Term:guide-entry|other}\")\" />")]
    [InlineData("<p>@Html.Terms(\"No {term:guide-entry|other} in this category.\")</p>")]
    [InlineData("<label>@Html.Terms(\"Camp\")</label>")]
    [InlineData("<a asp-controller=\"Events\" asp-action=\"Browse\">@Localizer[\"Events_BrowseTitle\"]</a>")]
    public void InTheEventsSection_ATokenOrAnotherWordPasses(string razor)
    {
        StockWordForTheGuideEntry(razor).Should().BeEmpty();
        Scan(razor, Words(eventsGuide: true)).Should().BeEmpty();
    }

    [HumansTheory]
    [InlineData("<span>@Model.MembershipTier</span>")]
    [InlineData("<span>@item.Tier.Value</span>")]
    [InlineData("<span>@(Model.IsBoardMember ? \"Board\" : Model.CurrentTier.ToString())</span>")]
    [InlineData("@foreach (var v in Enum.GetValues<IndicativeAudience>())\n{\n    <option value=\"@v\">@v</option>\n}")]
    public void RawEnumPrints_SeesAMemberNamePrinted(string razor) =>
        RawEnumPrints(razor, ["MembershipTier", "CurrentTier", "Tier"], ["MembershipTier", "IndicativeAudience"])
            .Should().NotBeEmpty();

    [HumansTheory]
    [InlineData("<span>@SharedLocalizer.EnumDisplay(Model.MembershipTier)</span>")]
    [InlineData("@if (Model.MembershipTier == MembershipTier.Volunteer) { <b>x</b> }")]
    [InlineData("<span asp-validation-for=\"MembershipTier\"></span>")]
    [InlineData("@if (Model.ApplicationTier.HasValue) { <b>x</b> }")]
    [InlineData("<a asp-route-tier=\"@Model.MembershipTier\">x</a>")]
    [InlineData("<b>@Html.Terms(item.MembershipTier.ToString())</b>")]
    [InlineData("@foreach (var v in Enum.GetValues<IndicativeAudience>())\n{\n    <option value=\"@v\">@Html.Terms(v.ToString())</option>\n}")]
    [InlineData("@foreach (var v in Enum.GetValues<SurveyStatus>())\n{\n    <option value=\"@v\">@v</option>\n}")]
    public void RawEnumPrints_IgnoresADisplayedOrComparedValue(string razor) =>
        RawEnumPrints(razor, ["MembershipTier", "CurrentTier", "ApplicationTier"], ["MembershipTier", "IndicativeAudience"])
            .Should().BeEmpty();

    private sealed record Hit(int Line, string Text);

    /// <summary>
    /// Where <paramref name="razor"/> prints a value of an enum whose members name a replaceable word as its member
    /// name: a property of such an enum written as output or through <c>ToString()</c>, or the loop variable of
    /// <c>Enum.GetValues&lt;T&gt;()</c> written as the text of an option.
    /// </summary>
    private static List<Hit> RawEnumPrints(string razor, IReadOnlyCollection<string> properties, IEnumerable<string> enumTypes)
    {
        var text = Comments.Replace(razor.ReplaceLineEndings("\n"), Blank);
        var names = string.Join('|', properties.Select(Regex.Escape));
        var types = string.Join('|', enumTypes.Select(Regex.Escape));
        var hits = new List<Hit>();
        void Add(int index, string what) => hits.Add(new Hit(text.AsSpan(0, index).Count('\n') + 1, what));

        // An attribute value (a route value, a data attribute) is data, not text a reader sees.
        foreach (Match print in Rx(@"(?<![""'=\w])@(?:\w+\??\.)*(?:" + names + @")(?:\.Value)?(?![\w(\[.])").Matches(text))
            Add(print.Index, print.Value);

        foreach (Match toString in Rx(@"(?<!Terms\()(?<![\w.])(?:\w+\??\.)*(?:" + names + @")(?:\.Value)?\.ToString\(\)").Matches(text))
            Add(toString.Index, toString.Value);

        var loop = Rx(@"foreach\s*\(\s*var\s+(?<v>\w+)\s+in\s+Enum\.GetValues<(?:" + types + @")>\(\)\s*\)\s*\{(?<body>.*?)\}", RegexOptions.Singleline);
        foreach (Match each in loop.Matches(text))
        {
            var variable = each.Groups["v"].Value;
            if (Rx(@">\s*@" + variable + @"\s*<").IsMatch(each.Groups["body"].Value))
                Add(each.Index, $"foreach ({variable}) prints the enum value as its member name");
        }

        return hits;
    }

    /// <summary>The <c>Terms("…")</c> literals in <paramref name="razor"/> that spell the guide entry's stock word.</summary>
    private static List<Hit> StockWordForTheGuideEntry(string razor)
    {
        var text = razor.ReplaceLineEndings("\n");
        return [.. TermsLiteral.Matches(text)
            .Where(literal => GuideEntryWord.IsMatch(literal.Groups["text"].Value))
            .Select(literal => new Hit(text.AsSpan(0, literal.Index).Count('\n') + 1, literal.Groups["text"].Value))];
    }

    private static Regex Words(bool eventsGuide) =>
        Rx(@"(?<![\w.])(?:" + Families + (eventsGuide ? "|" + EventsGuide : "") + @")(?!\w|\.\w)", RegexOptions.IgnoreCase);

    // Parentheses nested up to four deep; the second form treats string literals as opaque.
    private const string Parens = @"\((?:[^()]|\((?:[^()]|\((?:[^()]|\([^()]*\))*\))*\))*\)";
    private const string ParensWithStrings =
        @"\((?:[^()""]|""[^""]*""|\((?:[^()""]|""[^""]*""|\((?:[^()""]|""[^""]*"")*\))*\))*\)";

    private static readonly HashSet<string> DisplayAttributes = new(StringComparer.OrdinalIgnoreCase)
    {
        "title", "subtitle", "placeholder", "alt", "aria-label", "label", "data-confirm", "badge", "data-bs-title",
        "data-bs-content", "heading", "text", "description", "empty-text", "message",
    };

    private static readonly Regex Comments = Rx(@"@\*.*?\*@|<!--.*?-->|<style\b.*?</style>", RegexOptions.Singleline | RegexOptions.IgnoreCase);
    private static readonly Regex LineComment = Rx(@"(?<![:\w""'])//[^\n]*");
    private static readonly Regex Directive = Rx(@"^\s*@(?:using|model|inject|addTagHelper|inherits|namespace)\b[^\n]*", RegexOptions.Multiline);
    private static readonly Regex AlreadyThrough = Rx(@"\bTerms" + Parens + @"|\b\w*Localizer\[[^\]]*\]");
    private static readonly Regex Script = Rx(@"<script\b[^>]*>(?<body>.*?)</script>", RegexOptions.Singleline | RegexOptions.IgnoreCase);
    private static readonly Regex ScriptString = Rx(@"'(?<text>(?:[^'\\\n]|\\.)*)'|""(?<text>(?:[^""\\\n]|\\.)*)""|`(?<text>(?:[^`\\]|\\.)*)`");
    private static readonly Regex Selector = Rx(@"^\s*[.#\[<]");
    private static readonly Regex Attribute = Rx(@"(?<=[\s""])(?<name>[\w:.-]+)\s*=\s*""(?<value>(?:[^""@]|@(?!\()|@" + ParensWithStrings + @")*)""");
    private static readonly Regex StringLiteral = Rx(@"\$?""(?<text>(?:[^""\\\n]|\\.)*)""");
    // A string that is a route name, a comparison operand, an indexer key or a switch label is not display text.
    private static readonly Regex NotDisplayBefore = Rx(
        @"(?:[=!]=\s*|\[\s*|\bcase\s+|\b(?:Controller|Action)\s*[=:]\s*"
        + @"|\b(?:Url\.Action|RedirectToAction|nameof|string\.Equals|PartialAsync|Partial|InvokeAsync|IsInRole|Content|Id)\((?:[^()]|\([^()]*\))*)$");
    private static readonly Regex NotDisplayAfter = Rx(@"^\s*=>");
    private static readonly Regex Tag = Rx(@"<[^<>]*>");
    private static readonly Regex RazorCode = Rx(
        @"@(?:if|foreach|for|while|switch|using|lock)\s*" + Parens
        + "|@" + Parens
        + @"|@(?:await\s+)?[\w.]+(?:\[[^\]]*\]|" + Parens + @"|\.\w+)*");
    private static readonly Regex CodeLine = Rx(
        @"^\s*(?:(?:else\s+)?if\b|else\b|foreach\b|for\b|while\b|switch\b|[{}]|var\s|case\s|return\b|new\b|await\b|const\s"
        + @"|string\s|bool\s|int\s|\.|\)|=>|\w[\w.<>?\[\]]*\s*=[^=])");

    /// <summary>The literals in <paramref name="razor"/> that show one of <paramref name="words"/> to a reader.</summary>
    private static List<Hit> Scan(string razor, Regex words)
    {
        var hits = new List<Hit>();
        var text = razor.ReplaceLineEndings("\n");
        void Add(int position, string literal) =>
            hits.Add(new Hit(text.AsSpan(0, position).Count('\n') + 1, string.Join(' ', literal.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))));

        text = Comments.Replace(text, Blank);
        text = LineComment.Replace(text, Blank);
        text = Directive.Replace(text, Blank);
        text = AlreadyThrough.Replace(text, Blank);

        text = Script.Replace(text, script =>
        {
            var body = script.Groups["body"];
            foreach (Match literal in ScriptString.Matches(body.Value))
            {
                var value = literal.Groups["text"].Value;
                if (value.Any(char.IsWhiteSpace) && words.IsMatch(value) && !Selector.IsMatch(value))
                    Add(body.Index + literal.Index, value);
            }

            return Blank(script);
        });

        text = Attribute.Replace(text, attribute =>
        {
            if (DisplayAttributes.Contains(attribute.Groups["name"].Value) && words.IsMatch(attribute.Groups["value"].Value))
                Add(attribute.Index, attribute.Groups["value"].Value);
            return Blank(attribute);
        });

        text = StringLiteral.Replace(text, literal =>
        {
            if (words.IsMatch(literal.Groups["text"].Value))
            {
                var lineStart = text.LastIndexOf('\n', literal.Index) + 1;
                var lineEnd = text.IndexOf('\n', literal.Index + literal.Length);
                var before = text[lineStart..literal.Index];
                var after = text[(literal.Index + literal.Length)..(lineEnd < 0 ? text.Length : lineEnd)];
                if (!NotDisplayBefore.IsMatch(before) && !NotDisplayAfter.IsMatch(after))
                    Add(literal.Index, literal.Groups["text"].Value);
            }

            return Blank(literal);
        });

        text = Tag.Replace(text, Blank);
        text = RazorCode.Replace(text, Blank);

        var position = 0;
        foreach (var line in text.Split('\n'))
        {
            if (words.IsMatch(line) && !CodeLine.IsMatch(line))
                Add(position, line);
            position += line.Length + 1;
        }

        return hits;
    }

    // Keeps offsets and line numbers: every character but the newline becomes a space.
    private static string Blank(Match match) =>
        string.Create(match.Length, match.Value, static (span, value) =>
        {
            for (var i = 0; i < span.Length; i++)
                span[i] = value[i] == '\n' ? '\n' : ' ';
        });

    private static Regex Rx(string pattern, RegexOptions options = RegexOptions.None) =>
        new(pattern, options | RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, Timeout);

    private static IEnumerable<string> SourceFiles(string root, string pattern)
    {
        var separator = Path.DirectorySeparatorChar;
        return Directory
            .EnumerateFiles(Path.Combine(root, "src"), pattern, SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{separator}obj{separator}", StringComparison.Ordinal)
                        && !f.Contains($"{separator}bin{separator}", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal);
    }

    private static string Relative(string root, string path) =>
        Path.GetRelativePath(root, path).Replace(Path.DirectorySeparatorChar, '/');
}
