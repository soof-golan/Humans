<!-- freshness:triggers
  src/Sections/Humans.Shifts/Controllers/ShiftsController.cs
  src/Sections/Humans.Shifts/Models/ShiftBrowsePageBuilder.cs
  src/Sections/Humans.Shifts/Models/ShiftViewModels.cs
  src/Sections/Humans.Shifts/Views/Shifts/Index.cshtml
-->
<!-- freshness:flag-on-change
  Day-filter query param name/format, the openings-first ranking rule, or how the dropdown labels each day may have changed.
-->

# Day Filter

## Business Context

Volunteers browsing `/Shifts` had no way to jump straight to a specific calendar day — they had to scroll the full department/rota list to find out whether the day they're free is already fully booked. The day dropdown filters the shift list and surfaces open shifts first (nobodies-collective/Humans#889).

## User Stories

### US-Day.1: Filter the Browse Page to One Day
**As a** volunteer
**I want to** pick a single day from a dropdown
**So that** I only see shifts on the day I'm actually free

**Acceptance Criteria:**
- Dropdown defaults to "All Days" — unfiltered, same shift list as before this feature
- The dropdown is also the phase filter (it replaced the Set-up / Event / Strike phase cards): one group per phase that has browsable days, opening with a whole-phase option (`<phase> · <first day> — <last day>`, `?period=…`) followed by that phase's days
- Dropdown lists every calendar day that has at least one browsable shift, labeled `<phase> <weekday day month>` (e.g. "Pre-event Fri Jun 26", "Event Tuesday Jul 8") — phase is the build sub-period name (First crew / Set-up week / Pre-event week / Finishing weekend) or "Event" / "Strike"
- Each option is a link carrying the department, sort and tag filters; choosing one navigates to it, round-tripping via `?day=yyyy-MM-dd` (or `?period=…`), so the selection survives a page refresh or bookmark
- A day filter composes with the existing department and tag filters, but overrides the phase and date-range filters (one control, so they cannot both be chosen)
- A legacy multi-phase URL (`?periods=Build&periods=Strike`) still filters, but the dropdown cannot show it and reads "All Days"

### US-Day.2: Openings-First Ordering When a Day Is Selected
**As a** volunteer looking at one day
**I want to** see the rotas with the most open slots first
**So that** I don't waste time opening rotas that are already full

**Acceptance Criteria:**
- With a day selected, the flat ranked list (normally urgency-sorted) is instead ranked on total remaining slots, teams still taking turns
- Fully-booked rotas (zero remaining slots) sink to the bottom of the list rather than being hidden
- The urgency/department sort toggle is hidden while a day filter is active — the day filter owns the ordering

## Data Model

No new tables or fields. Derived entirely from the existing `IShiftManagement.GetBrowseShiftsAsync` browse query (`UrgentShiftInfo.Date` / `.Period`, `Shift.DayOffset`) and `BuildSubPeriodClassifier` (already used by the shift dashboard's sub-period filter).

### Day option list

`ShiftBrowsePageBuilder.BuildAsync` runs one extra unfiltered `GetBrowseShiftsAsync` call (same visibility flags as the main query, no department/date/day filter) and `BuildDayOptions` groups the results by calendar date, so the dropdown's option list stays stable regardless of which other filters are currently applied.

### Ranking

`ShiftBrowsePageBuilder.RankRotas` ranks the flat rota list on `Shifts.Sum(s => s.RemainingSlots)` when a day filter is active, in place of the normal `MaxUrgencyScore`; teams take turns either way (`memory/architecture/display-sort-in-controllers` — display ordering lives in the view-model assembly layer, not the service).

## Routes

No new routes. `GET /Shifts` gains one optional query parameter, `day` (ISO date, same format as the existing `fromDate`/`toDate` parameters).

## Authorization

No new gates. The day filter inherits `/Shifts`'s existing `[Authorize]` check and the page's existing admin-only/hidden-rota visibility rules (`GetBrowseShiftsAsync`'s `IncludeAdminOnly`/`IncludeHidden` flags, unchanged).

## Related Features

- [Shift Management](shift-management.md) — the day filter reads from the same browse query.
- [Department Coverage Pies](department-coverage-pies.md) — sibling filter on the same page; the day filter's date window also narrows the pies.
- Section invariants: [`src/Sections/Humans.Shifts/Docs/Shifts.md`](../Shifts.md).
