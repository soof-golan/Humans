<!-- freshness:triggers
  src/Humans.Web/Localization/Terminology*.cs
  src/Humans.Web/Terminology/**
  src/Humans.Web/Hosting/DeploymentPaths.cs
  src/Humans.Base/Hosting/IDeploymentPaths.cs
  src/Humans.Base/Localization/TerminologyWords.cs
  src/Humans.Base/Interfaces/ITerminology*.cs
  src/Humans.Base/Extensions/TerminologyExtensions.cs
  src/Sections/Humans.Settings/Services/TerminologyEditor.cs
  src/Sections/Humans.Teams/Services/CachingTeamService.cs
  tests/Humans.Web.Tests/Architecture/TerminologyLiteralTests.cs
-->
<!-- freshness:flag-on-change
  What a terminology can and cannot rename, who may edit it, and how its words are kept from becoming markup —
  review when the matching, layering or encoding rules change, when a new non-resx text source starts calling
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

The Shell wraps the localizer factories, so every resx string (`IStringLocalizer<T>`,
`IHtmlLocalizer`, `IViewLocalizer`, DataAnnotations) passes through the words on its way out.
The resx files are never touched.

- A save is live before it returns: the matcher and its caches are swapped whole. One server,
  in process; nothing to restart.
- No file and no edits: each lookup costs one empty check before the stock localizer.
- A name with no shipped file, or a malformed file: a startup warning says why, and only the
  stored edits (if any) apply.
- The file name is restricted to lowercase letters, digits and hyphens: the setting picks a
  reviewed file, it never carries text.
- Replacements are cached per language and string; format arguments are filled in afterwards
  and are never rewritten.
- The key shows on `/Debug/Configuration` under **Branding**.

Built-in system team names and descriptions ("Volunteers", "All active volunteers with signed
required documents") are seed data, not resx. The Teams read model applies the same term map
to them, per read, through `ITerminology`. The stored text, the slug and teams people named
themselves do not change; the team edit form shows the stored text.

## Text that is not a resx string

Admin and operator pages are exempt from localisation, so their text is literal English and
never passes the localizer. It reaches the terminology one way:

```cshtml
<label>@Html.Terms("Visible to volunteers")</label>
<page-header title="@Html.Terms("Camp roles")" />
@{ ViewData["Title"] = Html.Terms("Shift summary by camp"); }
.Column(Html.Terms("Camp"), r => r.CampName)
text: @Json.Serialize(Html.Terms("Confirmed volunteers"))   @* inside <script> *@
```

`Html.Terms` (and `HttpContext.Terms` in a view component or controller) lives in
`Humans.Base.Extensions.TerminologyExtensions`. Plain text in, plain text out: Razor encodes
the result like any string. Without a terminology, or in a host that registers none, it
returns its argument.

- Wrap the literal, never text a person typed (a camp's or team's name stays as typed), so
  keep format arguments outside: `@Html.Terms("No active barrios for") @Model.Event.EventName`.
- A member-facing string is not a literal: it belongs in the section's resx set.
- Do not inject `ITerminology` into a service. A refusal or status message is renamed where it
  is displayed.

Text that flows through one of these seams is renamed there, so its source stays a plain
literal:

| Text | Renamed in |
|---|---|
| Admin sidebar, tab strip and breadcrumb labels (`AdminNavGroup`, `AdminNavItem`) | `AdminNavItems`, `AdminBreadcrumbViewComponent` |
| Admin dashboard tile labels (`AdminTile.Label`) | `AdminSummaryViewComponent` |
| Member nav labels that are not a resource key | `SectionNav/Default.cshtml` |
| Access-matrix section name, roles and features | `AccessMatrix/Default.cshtml` |
| Role blurbs on the Staff page | `About/Staff.cshtml` |
| Flash messages (`SetSuccess`, `SetError`, `SetInfo`) | `TempDataAlertsViewComponent` |
| Sync-report step names | `Google/SyncResults.cshtml` |

A group label is also the merge identity and the sort key, so it is renamed at render only. A
flash message is renamed whole, typed names inside it included.

`AdminNavGroup.LabelKey` is for a label no word rule can rename: "Events" is also the festival,
so the Events group names `Nav_Events`, and a terminology that overrides that key renames the
sidebar row too. The key is read in English, as the admin chrome is in every culture.

`TerminologyLiteralTests` scans every view and `Section.cs` for a replaceable word (volunteer,
barrio, camp, asociado, colaborador; "event" inside the Events section) written as a bare
literal, and fails on one that is neither wrapped nor behind a seam. Its allowlist names the
few literals that keep the stock word on purpose.

## Editing in the browser

`/Settings#terminology` is shown to Board and Admin (`PolicyNames.BoardOrAdmin`); the writes
are `POST /Settings/Terminology/{language}` and `…/Reset`, under the same policy. Each language
has its list of words ("Replace" / "With"), an advanced list of exact text overrides, and a
preview of a few well-known texts. English and German start open.

The form shows the words in effect and marks each row *shipped*, *edited*, *added* or
*switched off*. Saving stores only what differs from the shipped file: a changed or new row
as an edit, a shipped row that was removed or emptied as a removal. "Remove all edits" drops
the stored edits for that language. Every save that changes something is audited (who, when,
"Terminology en: 3 words, 2 overrides changed.").

A save is refused, naming the row, when:

- a word or its replacement contains `<`, `>`, `{`, `}` or a control character, or is longer
  than 300 characters;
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
    "terms": { "volunteer": "co-creator", "volunteers": "co-creators", "an asociado": "a Verein member" },
    "keys":  { "Nav_Shifts": "Co-create", "EventsResource:Events_CardTitle": "Workshops" }
  }
}
```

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
written, terms are not applied to it, and it must keep the stock string's placeholders. Use a
key override when a word rule cannot say it:

- an ambiguous word. "Event" is both a guide entry and the festival itself, so there is no
  `event` term; the Events guide's own keys are overridden one by one.
- grammar. German `das Barrio` → `der Kiez` changes the article, so those sentences are keys.
- a word used as another part of speech ("humans who volunteer their time").

`TerminologyTests` loads every shipped file and fails on a key that no resx set has, that
drops a placeholder, or that the rules below would ignore.

## Words are plain text, never markup

A word or an override is untrusted plain text wherever it comes from, the shipped file
included. The encoding below is the guarantee; the save validation is a second line.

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
  markup with its own. Use word replacements for those texts. This is why the Events email
  bodies still say "event" under `kiezburn`.
- An override whose braces do not match the stock text's placeholders is not applied, and
  braces are stripped from a word: neither can break a `string.Format`.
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
- A bare "Event"/"Events" outside a resx key or `LabelKey`: no word rule can tell the guide
  entry from the festival. A phrase term can ("Moderate Events", "Event Categories").
- Markup-bearing texts as a whole (see above): only their words can change.
- Names people typed: teams, camps, shifts, events.
- System team names in audit entries already written, and in Google groups.
- Guide and legal markdown fetched from GitHub. Fork the content repository instead.
- Addresses beyond the first segment (see Addresses), CSS classes, configuration keys.
- Emails whose text is not built from resx.
- Background jobs render in the server's default culture, so a notification composed there
  gets that culture's entry.
- Which file ships (`Branding:Terminology`) and adding a language are deploy-time choices.
