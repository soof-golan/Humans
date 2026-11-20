<!-- freshness:triggers
  src/Humans.Web/Localization/Terminology*.cs
  src/Humans.Web/Terminology/**
  src/Humans.Base/Interfaces/ITerminology.cs
  src/Humans.Base/Extensions/TerminologyExtensions.cs
  src/Sections/Humans.Teams/Services/CachingTeamService.cs
  tests/Humans.Web.Tests/Architecture/TerminologyLiteralTests.cs
-->
<!-- freshness:flag-on-change
  What a terminology file can and cannot rename — review when the matching rules change, when a new non-resx text
  source starts calling ITerminology, when a seam in the "renamed in" table moves, or when the localizer
  registration in Program.cs moves.
-->

# Deployment Terminology

## Business Context

The stock vocabulary is Nobodies Collective's: volunteers, barrios, asociados, events. Another
organisation running Humans has its own words (Kiez Burn says co-creators, Kieze, Verein
members, workshops) and wants them without forking 250 resx files.

## How it works

`Branding:Terminology` (environment variable `Branding__Terminology`) names a JSON file in
`src/Humans.Web/Terminology/`. At startup the Shell reads it and wraps the localizer factory,
so every resx string (`IStringLocalizer<T>`, `IHtmlLocalizer`, `IViewLocalizer`,
DataAnnotations) passes through it on its way out. The resx files are never touched.

- Unset: the stock factory is registered untouched. No cost.
- A name with no shipped file, or a malformed file: a startup warning says why, and the stock
  words are used.
- The name is restricted to lowercase letters, digits and hyphens: the setting picks a
  reviewed file, it never carries text.
- Replacements are cached per culture and string; format arguments are filled in afterwards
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

## Writing a terminology file

`Terminology/kiezburn.json` is the worked example. One entry per culture; a culture that is
not in the file keeps the stock words, and `de-AT` uses `de`.

```jsonc
{
  "en": {
    "terms": { "volunteer": "co-creator", "volunteers": "co-creators", "an asociado": "a Verein member" },
    "keys":  { "Nav_Shifts": "Co-create", "EventsResource:Events_CardTitle": "Workshops" }
  }
}
```

**`terms`** replace a word wherever it appears in that culture's strings.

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

`TerminologyTests` loads every shipped file and fails on a key that no resx set has or that
drops a placeholder.

## What terminology does not reach

- Exception messages, validation errors a controller adds to `ModelState`, CSV and XLSX exports,
  text inside static `.js` files, and role titles (the access pill and the audit log spell them).
- A bare "Event"/"Events" outside a resx key or `LabelKey`: no word rule can tell the guide
  entry from the festival. A phrase term can ("Moderate Events", "Event Categories").
- Names people typed: teams, camps, shifts, events.
- System team names in audit entries already written, and in Google groups.
- Guide and legal markdown fetched from GitHub. Fork the content repository instead.
- URLs and routes (`/Barrios`, `/Shifts`), CSS classes, configuration keys.
- Emails whose text is not built from resx.
- Background jobs render in the server's default culture, so a notification composed there
  gets that culture's entry.
