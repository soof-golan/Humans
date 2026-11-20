<!-- freshness:triggers
  src/Humans.Web/Localization/Terminology*.cs
  src/Humans.Web/Terminology/**
  src/Humans.Base/Interfaces/ITerminology.cs
  src/Sections/Humans.Teams/Services/CachingTeamService.cs
-->
<!-- freshness:flag-on-change
  What a terminology file can and cannot rename — review when the matching rules change, when a new non-resx text
  source starts calling ITerminology, or when the localizer registration in Program.cs moves.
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

Built-in system team names ("Volunteers", "Barrio Leads") are seed data, not resx. The Teams
read model applies the same term map to them, per read, through `ITerminology`. The stored
name, the slug and teams people named themselves do not change.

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

- Text that is not a resx string: hardcoded English in admin and operator pages (exempt from
  localisation), access-matrix role labels, exception messages, CSV and XLSX exports.
- Names people typed: teams, camps, shifts, events.
- Descriptions of system teams, and the system team names on admin lists that read the
  database directly (`/Teams/Admin`), in audit entries already written, and in Google groups.
- Guide and legal markdown fetched from GitHub. Fork the content repository instead.
- URLs and routes (`/Barrios`, `/Shifts`), CSS classes, configuration keys.
- Emails whose text is not built from resx.
- Background jobs render in the server's default culture, so a notification composed there
  gets that culture's entry.
