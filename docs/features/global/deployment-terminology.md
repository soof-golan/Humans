<!-- freshness:triggers
  src/Humans.Web/Localization/Terminology*.cs
  src/Humans.Web/Terminology/**
  src/Humans.Web/Hosting/DeploymentPaths.cs
  src/Humans.Base/Hosting/IDeploymentPaths.cs
  src/Humans.Base/Localization/TerminologyWords.cs
  src/Humans.Base/Localization/NamedTerms.cs
  src/Humans.Base/Resources/TermsResource*.resx
  src/Humans.Base/Interfaces/ITerminology*.cs
  src/Humans.Base/Extensions/TerminologyExtensions.cs
  src/Sections/Humans.Settings/Services/TerminologyEditor.cs
  src/Sections/Humans.Teams/Services/CachingTeamService.cs
  tests/Humans.Web.Tests/Architecture/TerminologyLiteralTests.cs
-->
<!-- freshness:flag-on-change
  What a terminology can and cannot rename, who may edit it, and how its words are kept from becoming markup —
  review when the matching, layering or encoding rules change, when a named term or a form is added, when the
  order of operations changes, when a new non-resx text source starts calling
  ITerminology, when a seam in the "renamed in" table moves, or when the localizer registration in Program.cs moves.
-->

# Deployment Terminology

## Business Context

The stock vocabulary is Nobodies Collective's: volunteers, barrios, asociados, events. Another
organisation running Humans has its own words (Kiez Burn says co-creators, Kieze, Verein
members, workshops) and wants them without forking 250 resx files, and wants to adjust them
without a deploy.

## How it works

The words in effect come from two places, layered:

1. **A shipped file.** `Branding:Terminology` (environment variable `Branding__Terminology`)
   names a JSON file in `src/Humans.Web/Terminology/`. May be none.
2. **Stored edits.** Board and Admin edit the words at `/Settings#terminology`. The edits are
   kept in `system_settings` in the same JSON shape.

**Layering rule:** per language, an edit replaces the shipped entry of the same name; an edit
with an empty replacement removes the shipped entry; every other entry of both lists stays.
A language neither list names keeps the stock words. (`TerminologyWords.Layer`.)

A terminology says three kinds of thing, each in its own block per language:

| Block | Says | Use it for |
|---|---|---|
| `terms` | "replace this word wherever it appears" | a word with one meaning (volunteer, barrio) |
| `named` | "this concept is called …" ([Named terms](#named-terms)) | a concept whose stock word also means something else (the guide entry, "event") |
| `keys` | "this one text reads …" | what neither can say: grammar, a compound, a different sentence |

The Shell wraps the localizer factories, so every resx string (`IStringLocalizer<T>`,
`IHtmlLocalizer`, `IViewLocalizer`, DataAnnotations) passes through the words on its way out.
The resx files are never touched by a deployment.

**Order of operations**, for one text:

1. An exact-key override (`keys`) wins outright. Its text is used as written: no token, no
   word rule.
2. Otherwise the named terms in the text are resolved to their forms.
3. Then the word rules (`terms`) run on the rest. **A form a token produced is exempt**: a
   word rule never rewrites it, whole or in part, and a phrase rule cannot reach across into
   it. So a named term is renamed by defining it, never by a rule on its stock word.
4. Format arguments are filled in last and are never rewritten.

- A save is live before it returns: the matcher and its caches are swapped whole. One server,
  in process; nothing to restart.
- No file and no edits: a lookup costs the stock localizer and one scan of the text for a
  token. Only a text that has one is resolved, once: the result is cached.
- Resolved resource texts are cached per language and string, a bounded set. Any other text
  (`ITerminology.Apply`: literals, team names, flash messages) has a small cache of its own
  that is emptied when it fills, so one-off text can neither grow it nor push the resource
  texts out.
- A name with no shipped file, or a malformed file: a startup warning says why, and only the
  stored edits (if any) apply.
- The file name is restricted to lowercase letters, digits and hyphens: the setting picks a
  reviewed file, it never carries text.
- The key shows on `/Debug/Configuration` under **Branding**.

Built-in system team names and descriptions ("Volunteers", "All active volunteers with signed
required documents") are seed data, not resx. The Teams read model applies the same term map
to them, per read, through `ITerminology`. The stored text, the slug and teams people named
themselves do not change; the team edit form shows the stored text.

## Named terms

A word rule cannot tell two meanings of one word apart. "Event" is the festival ("The event
runs on human power", event settings, the active event) and it is an entry in the Events
guide, the programme of things participants host. Kiez Burn calls the second a workshop and
keeps the first. So the second is a **named term**: a text refers to the concept by name, and
each deployment gives the name its word forms per language.

```text
Browse {Term:guide-entry|other}          Browse Events        Browse Workshops
Withdraw this {term:guide-entry}?        Withdraw this event? Withdraw this workshop?
The {term:guide-entry} start and end must be … in the event timezone.
```

**Token.** `{term:<name>}` is the singular, `{term:<name>|<form>}` a named form, and a capital
`T` (`{Term:…}`) capitalises the first letter of the form for sentence or title position.
All-caps is CSS's business. A name is lowercase letters, digits and hyphens, and describes
the concept, not anybody's word for it. The token may appear in a resx value and in a literal
that passes `Html.Terms` or a rendering seam.

- It is resolved on the unformatted text, before `string.Format`: `{term:…}` is not a format
  item and never reaches one. Every brace group that starts `{term:` is consumed, known or
  not; an unknown term renders as its name. `NamedTermTests` fails the build on an unknown
  term or form in any resx or literal.
- Read a text that carries a token through `IStringLocalizer`. A `ResourceManager` of your
  own bypasses the resolver (`NamedTermTests` checks the keys such services read).

**Forms.** Every term has `one` (singular) and `other` (plural) in every language. A language
that needs more adds named forms: a case is `<case>` for the singular and `<case>-other` for
the plural (`dative-other`, `genitive`). **Fallback:** a form the definition in use does not
have falls back to `other` when its name ends in `-other`, and to `one` otherwise, so a
deployment that gives two forms is complete. German stock carries `short` / `short-other`
("Event", "Events"), because the stock German texts use the loanword in the navigation and a
few short messages; Kiez Burn defines no short form and gets "Workshop(s)" there.

**Stock forms** ship with the code in `src/Humans.Base/Resources/TermsResource*.resx`, one
key per form (`guide-entry.one`, `guide-entry.other`). With no terminology configured every
text renders exactly as it did before it carried a token, in all seven cultures;
`NamedTermTests` pins a sample against the old texts. The terms in that set are the terms the
code knows: an editor cannot invent one.

**A deployment's forms** are the `named` block, in the shipped file and in the stored edits:

```jsonc
{ "en": { "named": { "guide-entry": { "one": "workshop", "other": "workshops" } } } }
```

A term's forms are one entry: an edit replaces the shipped set whole, and an edit with no
form (`{}`) removes it, which brings the stock word back. A deployment's own forms are never
mixed with the stock ones. Write a form in lower case unless the language capitalises it
(German nouns).

**What a term does not do: agreement.** Nothing selects an article, an adjective ending or a
pronoun to match the term's gender, and nothing elides. Where the words around the token
depend on it, the exact-key override is still the tool:

- gender: "Diese Veranstaltung zurückziehen?" needs "Diesen Workshop zurückziehen?";
- English "an event" needs "a workshop";
- elision and euphony in French, Catalan and Italian (`l'{term:guide-entry}`,
  `d'{term:guide-entry|other}`, `ed {term:guide-entry|other}`) assume a vowel;
- a compound: the stock German joins the word to the next ("Veranstaltungsname",
  "Veranstaltungsguide") and Dutch does too ("evenementengids"), so those texts carry no
  token and a deployment overrides them.

A text that carries markup cannot be overridden (below), so it carries a token only where
nothing agrees with it. The English Events email bodies do; the other languages' bodies keep
the stock word, because "Deine Veranstaltung … sobald sie geprüft wurde" could not be put
right for a masculine word.

**Moving a word rule to a named term.** Volunteer, barrio and asociado are word rules today
and work, because each has one meaning. To make one a term: add its forms to
`TermsResource*.resx` in all seven cultures (plus any case form a language needs); replace
the word with the token in the resx values and literals that mean the concept, in each
language, leaving other uses alone; check that the stock rendering is unchanged; then move
the deployment's `terms` rows for it to `named` and delete the overrides the term makes
unnecessary. The word rules for the same word can stay while the conversion is partial: a
form a token produced is exempt from them.

## Text that is not a resx string

Admin and operator pages are exempt from localisation, so their text is literal English and
never passes the localizer. It reaches the terminology one way:

```cshtml
<label>@Html.Terms("Visible to volunteers")</label>
<page-header title="@Html.Terms("Camp roles")" />
@{ ViewData["Title"] = Html.Terms("Shift summary by camp"); }
.Column(Html.Terms("Camp"), r => r.CampName)
text: @Json.Serialize(Html.Terms("Confirmed volunteers"))   @* inside <script> *@
<page-header title="@Html.Terms("Moderate {Term:guide-entry|other}")" />
```

`Html.Terms` (and `HttpContext.Terms` in a view component or controller) lives in
`Humans.Base.Extensions.TerminologyExtensions`. Plain text in, plain text out: Razor encodes
the result like any string. Without a terminology, or in a host that registers none, it
returns the stock text: its argument, with any named term as its stock word.

- Wrap the literal, never text a person typed (a camp's or team's name stays as typed), so
  keep format arguments outside: `@Html.Terms("No active barrios for") @Model.Event.EventName`.
- A member-facing string is not a literal: it belongs in the section's resx set.
- Do not inject `ITerminology` into a service. A refusal or status message is renamed where it
  is displayed.
- An enum value is never printed as its member name: `MembershipTier.Colaborador` is a literal
  no localizer sees. Show it with `SharedLocalizer.EnumDisplay(value)` (key
  `Enum_<Type>_<Member>`, a resx string, so the words reach it). In text built outside a
  localizer (an email or notice argument), read it through the same localizer, in the
  recipient's culture (`GovernanceEmails.TierName`). An admin page may write
  `Html.Terms(value.ToString())`. `TerminologyLiteralTests` fails a view that prints a
  property of an enum whose members name a replaceable word.

Text that flows through one of these seams is renamed there, so its source stays a plain
literal:

| Text | Renamed in |
|---|---|
| Admin sidebar, tab strip and breadcrumb labels (`AdminNavGroup`, `AdminNavItem`) | `AdminNavItems`, `AdminBreadcrumbViewComponent` |
| Admin dashboard tile labels (`AdminTile.Label`) | `AdminSummaryViewComponent` |
| Member nav labels that are not a resource key | `SectionNav/Default.cshtml` |
| Access-matrix section name, roles and features | `AccessMatrix/Default.cshtml` |
| Role blurbs on the Staff page and the add-role form | `About/Staff.cshtml`, `RoleAssignments/AddRole.cshtml` |
| Flash messages (`SetSuccess`, `SetError`, `SetInfo`) | `TempDataAlertsViewComponent` |
| Sync-report step names | `Google/SyncResults.cshtml` |

A group label is also the merge identity and the sort key, so it is renamed at render only. A
flash message is renamed whole, typed names inside it included.

`AdminNavGroup.LabelKey` is for a group whose label is also its merge identity and sort key
and so cannot carry a token: the Events group names `Nav_Events`, whose text is the named
term, and the sidebar row follows it. The key is read in English, as the admin chrome is in
every culture.

`TerminologyLiteralTests` scans every view and `Section.cs` for a replaceable word (volunteer,
barrio, camp, asociado, colaborador, set-up, voluntell; "event" inside the Events section) written as a bare
literal, and fails on one that is neither wrapped nor behind a seam. Inside the Events section
it also fails a wrapped literal that spells "event" for the guide entry: there the word is
written `{term:guide-entry}`. Its allowlist names the few literals that keep the stock word on
purpose (in Events: the two that mean the festival).

## Editing in the browser

`/Settings#terminology` is shown to Board and Admin (`PolicyNames.BoardOrAdmin`); the writes
are `POST /Settings/Terminology/{language}` and `…/Reset`, under the same policy. Each language
has its list of words ("Replace" / "With"), a block of named terms, an advanced list of exact
text overrides, and a preview of a few well-known texts. English and German start open.

The named-terms block lists every term the code knows, with one field per form and the stock
word as the hint. Leaving every field of a term empty uses the stock word (and switches a
shipped term off).

The form shows the words in effect and marks each row *shipped*, *edited*, *added* or
*switched off* (a named term nobody defines is *stock*). Saving stores only what differs from
the shipped file: a changed or new row as an edit, a shipped row that was removed or emptied
as a removal. "Remove all edits" drops the stored edits for that language. Every save that
changes something is audited (who, when, "Terminology en: 3 words, 2 overrides changed.").

A save is refused, naming the row, when:

- a word or its replacement, or a form of a named term, contains `<`, `>`, `{`, `}` or a
  control character, or is longer than 300 characters;
- a named term is not one the code knows, or has a form but no singular;
- an override names a key no resource set has, does not keep exactly the original's
  placeholders, contains `<` or `>`, is longer than 2000 characters, or targets a text that
  carries HTML;
- a name is listed twice, or a language has more than 200 rows in a list.

`&`, quotes and apostrophes are ordinary characters and are allowed.

## Writing a terminology file

`Terminology/kiezburn.json` is the worked example. One entry per language; `de-AT` uses `de`.

```jsonc
{
  "en": {
    "terms": { "volunteer": "co-creator", "volunteers": "co-creators", "an asociado": "a Verein member",
               "colaborador": "active member", "a colaborador": "an active member" },
    "named": { "guide-entry": { "one": "workshop", "other": "workshops" } },
    "keys":  { "Nav_Shifts": "Co-create", "EventsResource:Events_Submission_SubmitTitle": "Submit a Workshop" }
  }
}
```

**`named`** gives a named term its forms: see [Named terms](#named-terms).

**`terms`** replace a word wherever it appears in that language's strings.

- Whole words only: `volunteer` does not touch `volunteering` or `Freiwilligenschichten`. A
  hyphen ends a word, so `Barrio` reaches `Barrio-Karte`.
- Nothing is inflected. Singular, plural and every case form is its own entry.
- Matching ignores case and the replacement follows the match: `Volunteer` → `Co-creator`,
  `VOLUNTEER` → `CO-CREATOR`, `volunteer` → the replacement as written (so write `Kiez`
  capitalised to keep it capitalised).
- A term may be a phrase (`an asociado`); the longest match wins.
- Format placeholders (`{0}`), HTML tags and attributes, URLs, email addresses and
  site-relative paths are left alone.

**`keys`** replace one resource string outright: `Key`, or `ResourceSet:Key` (the resource
class name, e.g. `SharedResource`) when two sets share a key. The text is used exactly as
written: terms are not applied to it, a token is not allowed in it, and it must keep the stock
string's placeholders. Use a key override when neither a word rule nor a named term can say
it:

- grammar. German `das Barrio` → `der Kiez` changes the article, and `die Veranstaltung` →
  `der Workshop` does too, so those sentences are keys.
- a compound the stock text writes as one word ("Veranstaltungsname" → "Workshop-Name").
- a word used as another part of speech ("humans who volunteer their time").
- a text that names the stock organisation ("Nobodies events: what's on …").

An ambiguous word is not a case for overrides: "event" is both a guide entry and the festival
itself, so there is no `event` word rule, and the guide entry is the named term `guide-entry`.

Under `kiezburn` the Events guide needs two English overrides ("a workshop"; the link preview
that names Nobodies) and, in German, the gendered sentences, the compounds and the two texts
where "dieses Barrio" becomes "diesen Kiez".

`TerminologyTests` loads every shipped file and fails on a key that no resx set has, that
drops a placeholder, or that the rules below would ignore, and on a named term the code does
not know or a form that holds markup.

## Words are plain text, never markup

A word, a form of a named term or an override is untrusted plain text wherever it comes from,
the shipped file included. The encoding below is the guarantee; the save validation is a
second line. A form goes through the same code path as a word, so "word" below means both.
(A *stock* form is not a deployment's text: it ships in the resx like the sentence around it
and is spliced in as written on every path, which is what keeps a stock page the same bytes.)

- **Plain localizer** (`IStringLocalizer`): the word is spliced in as written, and Razor
  encodes the result like any other string.
- **HTML localizer** (`IHtmlLocalizer`, `IViewLocalizer`): these emit the resource text as
  trusted HTML, so their factory is decorated separately and splices every word in
  HTML-encoded. It wraps the stock localizer, so no string passes the words twice.
- **A text that carries markup** (a tag or a character reference) is HTML whichever localizer
  read it, such as an email body or a string a view passes to `Html.Raw`: words are spliced
  into it HTML-encoded. The same goes for the `<Section>_Email_<Name>_<Part>` fragments of
  the HTML emails that carry no markup of their own (subjects stay plain text).
- **An override of a text that carries markup is not applied.** It could only replace trusted
  markup with its own. Use word replacements and named terms for those texts. This is why the
  German Events email bodies still say "Veranstaltung" under `kiezburn` (the English ones
  carry the term).
- Whether a text "carries markup" is decided on the text as written, before any form goes in:
  a form cannot turn a plain text into one that is treated as HTML.
- An override whose braces do not match the stock text's placeholders is not applied, and
  braces are stripped from a word or a form: none of them can break a `string.Format`.
- Views that pass a localized string to `Html.Raw`, and scripts that build markup from one,
  read it through the HTML localizer or escape it. A new one must do the same.

## Addresses

A terminology may also rename the first segment of a section's addresses, so the address bar
says the deployment's word too. `paths` sits beside the languages, in the file and in the
stored edits, and is the same in every language:

```jsonc
{ "paths": { "Barrios": "Kieze", "Camps": "Kieze", "Events": "Workshops", "Shifts": "Co-create" } }
```

**The routes are unchanged.** No controller, route attribute or route template is added:
this is a map laid over the existing routes at the edge of the pipeline, not an alias in the
sense of [`no-url-aliases`](../../../memory/product/no-url-aliases.md). A stock deployment has
no map and exactly the routes it had; a deployment with a map still has one set of routes and
one canonical address per page, and shows it under another first segment.

- **In.** Before routing, a request whose first segment is a deployment segment is rewritten
  (not redirected) to the canonical one, ignoring case, keeping the path base, the rest of
  the path and the query. Posts work at either address.
- **A GET or HEAD for the canonical address is answered `302` to the deployment's one**, so
  bookmarks, emails and hand-built links land on the address the deployment shows. Temporary,
  because the map is editable. Other methods are served where they arrive.
- **Out.** Every generated URL (`Url.Action`, the `asp-*` tag helpers, `RedirectToAction`)
  passes one decorated `LinkGenerator`; a literal `href="/Barrios/…"` or form `action` is
  rewritten by `SectionLinkTagHelper`. `SectionRoutes` maps a deployment segment back before
  resolving, so a link into a switched-off section is still hidden.
- Only the first segment is touched. `/api/…`, static files and `_content` never are.
- With no map: one empty check per request and per link.

**Rules**, applied to the shipped file, to a save and to whatever is stored (an entry that
breaks one is logged and left out, so a bad map cannot take pages away):

- the canonical segment is the first segment of a real page, and is not reserved: sign-in
  (`Account`, `signin-*`), `Settings`, `Home`, `Admin`, `api`, `health` and the static roots
  cannot be renamed. Settings and sign-in stay where they are so a map can always be undone;
- the deployment segment is 1 to 40 letters, digits or hyphens, is not reserved, and is not
  the first segment of any other page;
- two canonical segments share a deployment segment only when they are one page set under two
  names. That is `Barrios` and `Camps`, the one alias upstream sanctions.

Board and Admin edit the map in the **Addresses** block of `/Settings#terminology`; a save is
refused whole, with the reasons, if any entry of the resulting map breaks a rule.

**Limits.** The canonical address is what the app works in, so these keep it (and it keeps
working): links in emails and notifications built from `Email:BaseUrl`, URLs built in script,
redirects written as literal strings, and links on other sites. Deeper segments
(`/Shifts/Admin`), route parameters, API routes and file names are not renamed.

## What terminology does not reach

Still needs a file, code or another tool:

- Exception messages, validation errors a controller adds to `ModelState`, CSV and XLSX exports,
  text inside static `.js` files, and role titles (the access pill and the audit log spell them).
- Agreement around a named term (gender, article, elision) and compounds: an override per
  text, and not at all in a text that carries markup.
- A guide-entry "event" in another section's admin literal that nobody has written as a token
  yet: `TerminologyLiteralTests` enforces the token inside the Events section only.
- The Events role's title ("Events Admin") and the route and CSS names: they are names.
- Markup-bearing texts as a whole (see above): only their words and terms can change.
- Names people typed: teams, camps, shifts, events.
- System team names in audit entries already written, and in Google groups.
- Guide and legal markdown fetched from GitHub. Fork the content repository instead.
- Addresses beyond the first segment (see Addresses), CSS classes, configuration keys.
- Emails whose text is not built from resx.
- Background jobs render in the server's default culture, so a notification composed there
  gets that culture's entry.
- Which file ships (`Branding:Terminology`) and adding a language are deploy-time choices.
