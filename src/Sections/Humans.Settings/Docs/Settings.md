<!-- freshness:triggers
  src/Sections/Humans.Settings/**
  src/Sections/Humans.Camps/Services/CachingCampService.cs
  src/Sections/Humans.Events/Services/CachingEventService.cs
  src/Sections/Humans.Rideshare/Services/CachingRideshareService.cs
  src/Sections/Humans.Shifts/Services/CachingShiftViewService.cs
-->
<!-- freshness:flag-on-change
  The at-most-one-Active invariant, and "Settings mints event ids" — re-read both when the section's code changes.
-->

# Settings — Section Invariants

App-wide settings: the `settings_system_values` key/value store every section may read
and write through `ISettingsService`, and `settings_events`, the register of event
cycles and of which one is active.

## Concepts

The event form renders its nullable early-entry close with `ToIso8601` and parses it
with `DateFormattingExtensions.Iso8601InstantPattern`, using the shared seconds-precision UTC format.

- A **Setting** is one key/value row in `settings_system_values`. Well-known keys live
  in `SettingKeys`; values are strings, parsed by the caller.
- **EventSettings** is one event cycle's app-wide values: name, public year,
  gate-opening date, build/event/strike offsets, early-entry window and capacity,
  off-season flag, switched-off sections, map addresses. Crosses the boundary as `EventSettingsInfo`.
- **The event timezone is global.** One `settings_system_values` key, `Event:TimeZoneId`
  (absent means Europe/Madrid), applies to every event. `EventSettingsInfo.TimeZoneId`
  is filled from it on every read.
  The same zone is the organisation's zone for every org-local date (money, votes,
  surveys, sign-in links, and the dates Humans reads from and writes to Holded): Base's
  `IOrgTimeZone`, served from the settings cache.
  Never hardcode a zone id.
- **The retention period is global.** One `settings_system_values` key, `Retention:Days`
  (absent means 365, one event cycle), is how long temporary data is kept. The daily
  `RetentionPeriodJob` (03:40) asks every Base `IRetentionPeriodContributor` to delete
  what is older and audits each deletion with its count (`RetentionPeriodDeleted`); one
  contributor failing does not stop the others, and the run then reports as failed.
  Contributors never read the period. An admin sets it on `/Settings#retention`
  (`RetentionPeriodChanged`); below 1 day is refused.
- **EventSettingsStatus** is `Active` (at most one row), `Inactive`, `Deleted`.
  Other sections store the id, so a cycle ends by going `Inactive`; nothing sets
  `Deleted` today, and no path removes a row.
- **Settings mints event ids.** A new cycle is created at `/Settings#event` by
  saving the form with no id. Shifts' own `shift_event_settings` row carries only its
  section-local knobs and is created on demand the first time a rota or knob edit
  needs one.
- **`/Settings`** is the member-facing settings page: it renders whatever tabs
  sections contribute through `ISectionSettings` (in `Contracts/`, so a contributor
  opts in through the folder it already references, not through Base). Settings
  owns tab composition end to end (`SettingsTabComposition`,
  `SettingsTabsViewComponent`). A **tab label** is a `SharedResource` key
  (`Settings_TabEvent`), because the strip renders every contributor's label and
  cannot see their private resource sets.
- **The Events tab** (`/Settings#event`) is this section's own tab, pinned first
  (`Weight = int.MinValue`) because every other tab's settings hang off the event.
  An admin gets the timezone form, the event list (dates, status, Edit, Make
  active), "Create next event" (`?event=new`: the latest event's shape one year on,
  unsaved, inactive) and the event form posting to `/Settings/Admin`. Every other
  member gets the active event read-only (name, gate date, build/event/strike
  windows) and no list. Member-facing strings live in `SettingsResource`; the admin
  list and form are admin-exempt (`memory/code/localization-admin-exempt.md`).
- **`/Settings/Admin`** has no GET. Each POST is post-redirect-get on both outcomes:
  a refusal flashes the failing rule and redirects back to the tab (by id when the
  form carried one). `/Settings` is reached from the signed-in user menu
  (`ISectionChrome` → `SettingsUserMenuViewComponent`) and the admin nav.

## Data Model

### Setting

**Table:** `settings_system_values`

| Property | Type | Notes |
|----------|------|-------|
| Key | string | PK |
| Value | string | |

### EventSettings

**Table:** `settings_events`

| Property | Type | Notes |
|----------|------|-------|
| Id | Guid | PK — minted here for a new cycle; Shifts creates its own knobs row against this id on demand |
| EventName | string | |
| Year | int | Always `GateOpeningDate.Year`; never edited on its own |
| TimeZoneId | string | IANA; a copy of the global `Event:TimeZoneId`, written on save and never read |
| GateOpeningDate | LocalDate | Day 0 of every offset |
| BuildStartOffset | int | Negative |
| EventEndOffset / StrikeEndOffset | int | |
| StrikeStartTime | time? | Optional time on the last event day from which strike begins (a Sunday-noon strike); null means strike begins the day after. `IEventSettingsInfo.FirstStrikeDayOffset` derives the first strike day from it. A fork column. |
| EarlyEntryCapacity | JSON `Dictionary<int,int>` | Step function, day offset → capacity; dictionary equality and hashing ignore insertion order |
| BarriosEarlyEntryAllocation | JSON, nullable | |
| EarlyEntryClose | Instant, nullable | |
| EarlyEntryStartOffset | int?, nullable | Negative day offset from `GateOpeningDate`; null until configured. Validated `BuildStartOffset ≤ value < 0`. Resolved date = `GateOpeningDate.PlusDays(offset)`. Camps' `IEarlyEntryProvider` reads it via `ISettingsService`. |
| Status | EventSettingsStatus | |
| IsOffSeason | bool | Admin-set "this cycle is wrapped" switch, a checkbox on the event form. Tickets' and Shifts' member-dashboard cards hide behind it. Deriving it from `StrikeEndOffset` is deferred to the settings revamp. |
| SwitchedOffSections | JSON `List<string>`, nullable | Section names switched off while this event is active; null is none. Read by everything else through `ISectionSwitches` ([section-activation](../../../../docs/features/global/section-activation.md#per-event-switches)). |
| MapEmbedUrl | string(1000), nullable | Absolute https address of the event's external map (its placement site); null is none. Used only while the event is active |
| MapSignInUrl | string(1000), nullable | Absolute https address on the map's own server that signs the visitor in; null skips the step. Used only while the event is active |
| CreatedAt / UpdatedAt | Instant | Stamped by the repository upsert |

**Indexes / constraints:** PKs only — every row rule below is service-enforced
(`memory/architecture/db-enforcement-minimal.md`).

Own `SettingsDbContext`, migrations under `Data/Migrations/`, history table
named by `SectionMigrationsHistory.TableFor`.

## Actors & Roles

| Actor | Capabilities |
|-------|--------------|
| Any section (code) | Read/write `settings_system_values` keys and read the timezone via `ISettingsService`; read `settings_events` via `GetActiveEventSettings` / `GetEventSettingsByIdAsync` / `GetAllEventSettingsAsync` |
| Any authenticated member | Views the active event's values, read-only, on the `/Settings#event` tab; follows `/Wiki` while its address is set and views `/Map` while the active event has a map |
| Admin | Edits event rows (including which sections are switched off for the event and its map addresses), starts a new cycle, makes an event active and sets the timezone, from the `/Settings#event` tab, and sets the retention period from the admin-only `/Settings#retention` tab (both post to `SettingsAdminController`); sets the wiki and privacy policy links on the event tab (posts to `SettingsLinksController`) |
| Board, Admin | Edit the deployment's terminology on the `/Settings#terminology` tab (posts to `SettingsTerminologyController`) |

`SettingsAdminController` is `PolicyNames.AdminOnly`, class-level (pinned in
`tests/Humans.Settings.Tests/SettingsArchitectureTests.cs`; per-route detail in
[`authorization.md`](authorization.md)); `SettingsTerminologyController` is
`PolicyNames.BoardOrAdmin`, class-level (`SettingsTerminologyControllerTests`);
`/Settings` itself is `[Authorize]` only.

## Invariants

- **At most one `Active` row in `settings_events`; zero is legal** (a cycle ends
  by deactivation). An admin save is refused while another row is active
  (`AnyOtherActiveEventSettingsAsync(excludingId)`); this is the only home of the
  rule — Shifts' knobs row carries no active flag of its own.
- **Switching the active event is one step.** `ActivateEventSettingsAsync` sets the
  target Active and the previous active row Inactive in one database save. The
  form's own Active box still refuses a second active row.
- **Event windows stay ordered.** `0 ≤ EventEndOffset ≤ StrikeEndOffset`:
  gate-opening day belongs to the event, and strike cannot end before the event
  does. Equal end offsets are valid (no strike days). Admin saves and seeded
  activation reject inverted windows before any write.
- **`EarlyEntryStartOffset`, when set, stays inside the build window**:
  `BuildStartOffset ≤ EarlyEntryStartOffset < 0`, enforced in
  `Service.SaveEventSettingsAsync` (`ServiceTests`); null (not yet configured)
  always passes.
- **Only a switchable section can be switched off.** A save naming a section
  that is unknown, deactivated, or declares `ISection.CanBeSwitchedOff` false
  (Settings itself among them, so the form that undoes a switch stays reachable),
  or a `<Section>/<Part>` the catalog does not list for a switchable section,
  is refused before any write (`ServiceTests`). The list applies only while its
  event is the active one; `SectionSwitches` caches the active event's list and
  every event-settings write flushes it.
- **A stored name survives a section rename.** Reads resolve each stored name
  through `ISectionCatalog.TryResolve`, which knows `ISection.FormerNames`
  (Google answers to `GoogleIntegration`), so the switch, the form and the next
  save all see the current name. A name no section answers to stays as stored.
- **Beyond nav and pages, an off section also drops out of:** notification
  meters, the Shifts page banners, the Teams shifts and roles parts, admin
  sidebar items that point into it (the rest of their group stays), the
  helper's section index, and notification click-throughs (which fall back to
  the inbox). Its recurring jobs are unscheduled within a minute and come back
  when it is switched on, except retention, the email outbox and the legal
  document sync (`[StaysOnWhenSectionIsOff]`).
- **The top nav names the active event without a query per page.**
  `ActiveEventNameViewComponent` reads the name from the same `SectionSwitches`
  holder (one cached read serves the list and the name). It renders nothing for
  a signed-out visitor, with no active event, or when the read fails; the name is
  HTML-encoded (`ActiveEventNameViewComponentTests`).
- **Calendar dates must be representable.** Admin saves and seeded activation
  reject gate/offset combinations whose dates, or the following day, fall outside
  BCL date support, before any write.
- **Events never overlap.** An admin save is refused when its build-start to
  strike-end window (inclusive days) overlaps any other non-Deleted event's,
  naming that event. Several events in one year are allowed. Seeded activation
  skips the check.
- **The timezone is a known IANA id.** `SaveTimeZoneAsync` refuses anything else.
- **The wiki link is an absolute https address, or empty.** One `settings_system_values`
  key, `Links:WikiUrl`, set by an admin from the `/Settings#event` tab
  (`SaveWikiUrlAsync`, audited as entity `WikiLink`). While it is set the top nav
  shows a Wiki entry that goes to `/Wiki`, which redirects there; empty hides the
  entry and `/Wiki` answers 404. `ExternalLinks` holds the value in memory, read
  at startup and replaced by that one write path.
- **The map belongs to the event, and only the active event's counts.** Each event
  row carries its own `MapEmbedUrl` and `MapSignInUrl` (each an absolute https
  address or empty, stored trimmed or null), edited on the event form and saved,
  validated and audited with the rest of the row (`SaveEventSettingsAsync`). A new
  cycle's form ("Create next event") starts with no map address, since each event
  has its own placement site, and the previous sign-in address. `SectionSwitches`
  holds the active event's addresses in memory with its switches and name, flushed
  by every event-settings write; with no active event, or a failed read, there is
  no map (`SectionSwitchesTests`, `ServiceTests.InactiveEventsMap_HasNoEffect`).
- **The embedded map shows while the active event has one.** The top nav shows a
  Map entry (where City Planning's sits) that goes to `/Map`: the standard layout
  with the address in an iframe under the nav (`allow="geolocation"`, no sandbox)
  and an "open in a new tab" corner button over it. No address hides the entry and
  `/Map` answers 404.
- **The app-wide map keys are legacy, read only as a fallback.** `Links:MapEmbedUrl`
  and `Links:MapSignInUrl` (`ExternalLinks.LegacyMap*Key`) predate per-event maps and
  have no write path. While one is set it stands in for the active event's empty
  field. The `settings.map-addresses-to-active-event` data migration
  (`/Debug/DataMigrations`, contributed by `KiezBurnContributions`) lists them,
  copies each onto the active event where the event has none (a normal audited
  event save naming the applying admin), then clears the key; with no active event
  it does nothing and stays pending. Once production reports it done, a retirement
  PR deletes the migration, the fallback and the two keys.
- **An organisation may point at its own privacy policy.** Key
  `Links:PrivacyPolicyUrl` (absolute https or empty; `SavePrivacyPolicyUrlAsync`,
  audited as entity `PrivacyPolicyLink`). While it is set, the Shell's built-in
  policy page (`/Home/Privacy`, which every policy link on the site points at)
  redirects to it; it reads the address through `IPrivacyPolicyLink`, held in
  memory by `ExternalLinks`, so that public page still needs no database. A
  member's own visibility settings (`/Profile/Privacy`) are a different page and
  unaffected.
- **The embedded map may have a sign-in step.** The active event's
  `MapSignInUrl` is an address on the map's own server. A frame cannot take a
  visitor through the identity provider the two sites share, so while it is
  set, `/Map` first redirects the whole tab to it with
  `?return_to=<this site>/Map?sso=1`, once per browser session, and renders the
  frame when the tab comes back, signed in there or not. The session cookie
  `map-sso` is set before leaving and is the loop guard: with it, or with the
  `sso` marker in the query, `/Map` never redirects. The other server decides
  which return addresses it accepts.
- **Only the active event's map origin is allowed to be framed.** `KiezBurnContributions`
  contributes the address through `ISectionFrameSources`; the Shell (`FrameOrigins`) reduces it to
  `https://host[:port]` and, only while one is set, adds
  `frame-src 'self' <origin>` to the Content-Security-Policy and lists the origin
  under `geolocation` in the Permissions-Policy (otherwise `geolocation=()`).
  Limits, not solved here: the embedded site must itself allow this origin to
  frame it (its `frame-ancestors`), and its sign-in cookie travels inside the
  frame only when both sites share a registrable domain.
- **Terminology edits are stored here and in effect in the Shell.** The
  `/Settings#terminology` tab edits the deployment's words
  ([deployment-terminology](../../../../docs/features/global/deployment-terminology.md)).
  `TerminologyEditor` validates a save, stores only what differs from the shipped
  file, hands the edits to the Shell's matcher through `ITerminologyEdits` (Base)
  before returning, and audits the change as entity `Terminology`. An unchanged
  save writes and audits nothing. `TerminologyEditsLoader` puts the stored edits
  into effect at startup; if that read fails, only the shipped words apply.
- **The edits are one JSON value split across keys.** `settings_system_values.Value`
  holds 1000 characters, so `Branding:Terminology` holds the number of parts and
  `Branding:Terminology:0`, `:1`, … the JSON in order (ASCII, so a part never
  splits a character). All parts are written in one save
  (`ISettingsRepository.SetValuesAsync`); parts beyond the count are stale and
  ignored.
- **A named term is edited by form, and only a term the code knows.** The tab
  lists every term of the stock set (`NamedTerms.Names`) with one field per form
  and the stock word as the hint. A term's forms are stored whole when they differ
  from the shipped ones, as an empty set when every field is emptied (the stock
  word is back), and not at all when they match the file; a term the post does not
  mention keeps its stored edit. A save refuses a term the code does not know and
  forms without a singular.
- **A stored word is plain text.** A save refuses `<`, `>`, braces and control
  characters in a word or a form, and an override that names no key, changes the
  placeholders or targets a text carrying HTML. The Shell encodes every word where
  it is emitted regardless; the tab renders stored values only through Razor's
  encoder and adds rows by cloning a `<template>`.
- **The address map is saved whole or not at all.** The tab's Addresses block
  posts to `/Settings/Terminology/Addresses`; `SavePathsAsync` asks the Shell
  (`IDeploymentPaths.Problems`) about the map the save would produce, shipped
  entries included, and refuses with every reason if one entry breaks a rule.
  `Settings` and sign-in are never mappable, and the Shell leaves out a stored
  entry that breaks a rule, so no map can take this page away.
- **Admin save refusals are results.** Invalid dates, early-entry offsets,
  overlaps and competing active cycles return refusal results before any write,
  audit or listener notification. Unexpected dependency failures propagate.
  Seeded activation throws on invalid dates instead.
- **Admin writes name their actor.** Save, make active and timezone resolve the
  signed-in account before writing; a missing account is challenged and a
  cancelled lookup writes nothing.
- **Every posted event form is complete.** Every rendered field is `[BindRequired]`,
  so a missing key cannot mint a cycle or reset values through defaults. An
  explicitly blank id still starts a new cycle; blank optional early-entry values
  clear them.
- **Writes to `settings_events` stay inside the section.** The event writes live
  on the internal `ISettingsWriteService`, not on the `ISettingsService` contract.
- EF entities never leave the section; the cross-section surface is the
  `Contracts/` folder (namespace `Humans.Settings.Contracts`).

## Negative Access Rules

- `/Settings/Admin` has no GET; it 404s for everyone, admin or not.
- A non-admin **cannot** edit the Event tab: they get the read-only rendering
  (no `<form>`, no list, no inputs to POST), `?event=` is ignored for them, and a
  POST to `SettingsAdminController` still requires `PolicyNames.AdminOnly`.
- A member who is neither Board nor Admin **cannot** see the Terminology tab or
  post to `SettingsTerminologyController`; it has no GET.
- `/Map` and `/Wiki` require sign-in, and answer 404 while their address is empty.
- Code outside the section **cannot** write `settings_events` —
  `ISettingsService` carries no event-settings write.

## Triggers

- **Every admin write is audited** as `SettingsAuditActions.EventSettingsUpdated`,
  naming the actor: a save (entity `EventSettings`, the saved values), a make-active
  (entity `EventSettings`, the target and the rows set inactive) and a timezone
  change (entity `EventTimeZone`, old and new zone).
- **Every write that may have changed a cycle notifies every
  `IEventSettingsChangeListener`, before the audit, even when persistence throws
  after committing**: a save notifies its id, make-active the target and the
  former active row, a timezone change every event, and seeding each row it changed. Refusals notify nobody.
- The integration test host calls `IEventSettingsSeeding.CreateActiveEventAsync` before
  seeding Shifts fixtures against the same id. Seeding writes no audit entry — it has no real actor.

## Cross-Section Dependencies

Declared in `Humans.Settings.csproj`: `Humans.Base` only. `IAuditLogService` and
`IUserService` (the controller's base-class dependency) live in Base. Everything
below is another section reaching *in* through `Contracts/`, or implementing a seam.

The event-cycle readers are deliberately not listed: the set is most of the app,
too wide to keep in step by hand. Derive it from the call sites.

| Direction | Section | Through |
|---|---|---|
| in | every section that renders a date, a phase or an early-entry window | `ISettingsService.GetActiveEventSettings` / `GetEventSettingsByIdAsync` / `GetAllEventSettingsAsync`. Not enumerated — see above |
| in | Development | `IEventSettingsSeeding`, from the dashboard seeder |
| in | Workgroups | `ISettingsService.GetValueAsync` — legacy root-folder fallback until its admin saves section-owned `workgroup_settings`; no new writes. `ISettingsService.GetTimeZoneIdAsync` — the default zone of the meeting form |
| in | Email | `ISettingsService` (`IsEmailSendingPaused`) |
| in | Monitor | `ISettingsService` (`DriveActivityMonitor:LastRunAt`) |
| in (seam) | Camps, Events, Rideshare, Shifts | implement `IEventSettingsChangeListener`: Shifts' `CachingShiftViewService` (flushes every `ShiftUserView` and forwards the id to its dashboard aggregates), Events' `CachingEventService` (its guide settings carry the timezone), Camps' `CachingCampService` (open seasons derive from events), Rideshare's `CachingRideshareService` (clears its cache). Settings names no consumer and references no consuming section |
| in (seam) | sections with settings | implement `ISectionSettings` to contribute a `/Settings` tab |
| out (seam) | AuditLog (temporary side) | `IRetentionPeriodContributor` (Base): the retention job's fan-out. Settings names no contributor |

- **Audit actions:** declared on `SettingsAuditActions` (`src/Sections/Humans.Settings/SettingsAuditActions.cs`), one `AuditActionDefinition` each, written through `IAuditLogService`: `EventSettingsUpdated`, `RetentionPeriodChanged`, `RetentionPeriodDeleted`.

## Architecture

**Owning services:** `Service`, behind `CachingSettingsService` (the Singleton
registered as `ISettingsService`, `ISettingsWriteService` and `IEventSettingsSeeding`)
**Owned tables:** `settings_system_values`, `settings_events`
**Status:** (A) — own project, own context, repository-only data access.
`CachingSettingsService` holds every event row, the timezone and every
`settings_system_values` row in memory, so neither the event reads nor the key reads
(`GetValueAsync`) reach the database. It loads at startup, and `Service` reloads it on
every key, event or timezone write, before it tells the `IEventSettingsChangeListener`s.
`GetActiveEventSettings()` is synchronous: it only reads that copy, and the database-backed
`Service` throws `NotSupportedException` for it.
**Contributes:** through `Section`: `ISectionSettings` — the `/Settings#event`
tab, rendered by `EventSettingsTabViewComponent`, and the admin-only `/Settings#retention`
tab, rendered by `RetentionSettingsTabViewComponent`; `ISectionJobs` — `settings-retention-period`; `ISectionChrome` — the
`/Settings` link in the signed-in user menu (`user-menu` slot); `ISectionAdminNav`
— the admin shell's "Event settings" item.

Kiez Burn fork, through `KiezBurnContributions` (`KiezBurn.cs`): the `/Settings#terminology` tab; the active
event's name beside the brand (`header-brand` slot); `ISectionNav` — the Map and Wiki entries;
`ISectionFrameSources` — the active event's map address; `ISectionDataMigrations` — `settings.map-addresses-to-active-event`.

Detail on the repository surface: [`data-access.md`](data-access.md).
