<!-- freshness:triggers
  src/Humans.Web/Localization/Terminology*.cs
  src/Humans.Web/Terminology/**
  src/Humans.Base/Localization/TerminologyWords.cs
  src/Humans.Base/Interfaces/ITerminology*.cs
  src/Sections/Humans.Settings/Services/TerminologyEditor.cs
  src/Sections/Humans.Teams/Services/CachingTeamService.cs
-->
<!-- freshness:flag-on-change
  What a terminology can and cannot rename, who may edit it, and how its words are kept from becoming markup —
  review when the matching, layering or encoding rules change, when a new non-resx text source starts calling
  ITerminology, or when the localizer registration in Program.cs moves.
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

Built-in system team names ("Volunteers", "Barrio Leads") are seed data, not resx. The Teams
read model applies the same term map to them, per read, through `ITerminology`. The stored
name, the slug and teams people named themselves do not change.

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

## What terminology does not reach

Still needs a file, code or another tool:

- Text that is not a resx string: hardcoded English in admin and operator pages (exempt from
  localisation), access-matrix role labels, exception messages, CSV and XLSX exports.
- Markup-bearing texts as a whole (see above): only their words can change.
- Names people typed: teams, camps, shifts, events.
- Descriptions of system teams, and the system team names on admin lists that read the
  database directly (`/Teams/Admin`), in audit entries already written, and in Google groups.
- Guide and legal markdown fetched from GitHub. Fork the content repository instead.
- URLs and routes (`/Barrios`, `/Shifts`), CSS classes, configuration keys.
- Emails whose text is not built from resx.
- Background jobs render in the server's default culture, so a notification composed there
  gets that culture's entry.
- Which file ships (`Branding:Terminology`) and adding a language are deploy-time choices.
