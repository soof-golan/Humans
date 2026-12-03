using Humans.Shifts.Services;
using Humans.Shifts.Services.Dtos;
using Humans.Shifts.Contracts;
using Humans.Teams.Contracts;
using Humans.Shifts.Domain;
using NodaTime;
using NodaTime.Text;

namespace Humans.Shifts.Models;

/// <summary><see cref="UserTagPreferences"/> are the raw rows from the cached <c>ShiftUserView</c>.</summary>
internal sealed record ShiftBrowsePageRequest(
    BurnSettingsInfo EventSettings,
    IReadOnlyList<ShiftUserSignup> UserSignups,
    IReadOnlyList<VolunteerTagPreference> UserTagPreferences,
    IReadOnlyList<UserSignupConflictItem> UserActiveSignups,
    Guid? DepartmentId,
    string? FromDate,
    string? ToDate,
    string? Period,
    string? Day,
    IReadOnlyList<Guid>? TagIds,
    string? Sort,
    IReadOnlyList<string>? Periods,
    bool IsPrivileged,
    Guid UserId);

internal sealed class ShiftBrowsePageBuilder(
    IShiftManagement shiftManagement,
    IBurnSettingsService burnSettings,
    ITeamService teamService)
{
    /// <summary>
    /// <c>ShiftSignupHelper.ResolveActiveStatuses</c> is the same rule over the boundary shape; this one reads the
    /// section's own rows.
    /// </summary>
    private static (HashSet<Guid> ShiftIds, Dictionary<Guid, SignupStatus> Statuses) ResolveActiveStatuses(
        IEnumerable<(Guid ShiftId, SignupStatus Status)> signups)
    {
        var active = signups
            .Where(s => s.Status is SignupStatus.Confirmed or SignupStatus.Pending)
            .ToList();
        return (
            active.Select(s => s.ShiftId).ToHashSet(),
            active.ToDictionary(s => s.ShiftId, s => s.Status));
    }

    public async Task<ShiftBrowseViewModel> BuildAsync(ShiftBrowsePageRequest request, CancellationToken ct = default)
    {
        var es = request.EventSettings;
        var period = request.Period;
        var (filterFromDate, filterToDate) = ParseDateFilters(request.FromDate, request.ToDate);

        if ((!string.IsNullOrEmpty(request.FromDate) || !string.IsNullOrEmpty(request.ToDate)) && !string.IsNullOrEmpty(period))
            period = null;

        // The day filter wins over phase and date range: a separate control, not meant to compose with them.
        var filterDay = !string.IsNullOrEmpty(request.Day) && LocalDatePattern.Iso.Parse(request.Day) is { Success: true } dayResult
            ? dayResult.Value
            : (LocalDate?)null;
        if (filterDay.HasValue)
        {
            filterFromDate = filterDay;
            filterToDate = filterDay;
            period = null;
        }

        var activePeriods = filterDay.HasValue ? [] : ParseActivePeriods(request.Periods, period);
        var allPeriodsSelected = activePeriods.Count == 3 ||
            (activePeriods.Count == 0 && string.IsNullOrEmpty(period));

        // Always filtered by period too: with a strike start time the last event day holds both event and strike.
        var postFilterByPeriod = activePeriods.Count > 0 && !allPeriodsSelected;
        if (postFilterByPeriod && activePeriods.Count == 1)
        {
            var (periodFrom, periodTo) = ShiftFilterResolver.ResolvePeriodRange(activePeriods[0], es);
            filterFromDate ??= periodFrom;
            filterToDate ??= periodTo;
        }

        var browseFlags = ShiftBrowseQueryFlags.IncludeSignups;
        if (request.IsPrivileged)
            browseFlags |= ShiftBrowseQueryFlags.IncludeAdminOnly | ShiftBrowseQueryFlags.IncludeHidden;

        var urgentShifts = await shiftManagement.GetBrowseShiftsAsync(new ShiftBrowseQuery(
            es.Id,
            request.DepartmentId,
            filterFromDate,
            filterToDate,
            browseFlags), ct);

        var periodFilteredShifts = postFilterByPeriod
            ? urgentShifts.Where(u => activePeriods.Contains(u.Period)).ToList()
            : urgentShifts;

        var activeTagFilter = request.TagIds?.Where(id => id != Guid.Empty).ToList() ?? [];
        var filteredShifts = activeTagFilter.Count > 0
            ? periodFilteredShifts.Where(u => u.Rota.Tags.Any(t => activeTagFilter.Contains(t.Id))).ToList()
            : periodFilteredShifts;

        var teamsById = await teamService.GetTeamsAsync(ct);
        var departments = BuildDepartmentGroups(filteredShifts, teamsById);
        // The day filter forces the flat, openings-ranked view; department grouping can't express "most openings first".
        var isUrgencySort = filterDay.HasValue || !string.Equals(request.Sort, "department", StringComparison.OrdinalIgnoreCase);

        var allDepartments = await GetDepartmentOptionsAsync(request.DepartmentId, departments, es.Id, ct);
        var allTags = await shiftManagement.GetTagsAsync(ct: ct);
        // Unfiltered, so the day options and the order of the pies hold still as the viewer narrows other filters.
        var allShifts = await shiftManagement.GetBrowseShiftsAsync(
            new ShiftBrowseQuery(es.Id, null, null, null, browseFlags), ct);
        var dayOptions = BuildDayOptions(allShifts, es);
        var (userSignupShiftIds, userSignupStatuses) = ResolveActiveStatuses(request.UserSignups.Select(s => (s.ShiftId, s.Status)));

        // Pies use the shift list's date window so the percentages match the filter. Each promoted sub-team renders
        // right after its parent (memory/architecture/display-sort-in-controllers).
        var needByTeam = allShifts
            .Where(u => (filterFromDate is null || u.Date >= filterFromDate) && (filterToDate is null || u.Date <= filterToDate))
            .GroupBy(u => u.Rota.TeamId)
            .ToDictionary(g => g.Key, g => g.Max(u => u.UrgencyScore));
        var coveragePies = OrderPiesGroupedByParent(
            await shiftManagement.GetDepartmentCoveragePiesAsync(
                es.Id, filterFromDate, filterToDate, ct: ct),
            pie => ShiftStaffingAggregation.ResolveDepartmentTeamIds(pie.TeamId, teamsById)
                .Max(id => needByTeam.GetValueOrDefault(id)));

        return new ShiftBrowseViewModel
        {
            EventSettings = es,
            FilterDepartmentId = request.DepartmentId,
            FilterFromDate = request.FromDate,
            FilterToDate = request.ToDate,
            FilterPeriod = period,
            FilterPeriods = activePeriods.Select(p => p.ToString()).ToList(),
            FilterDay = filterDay.HasValue ? request.Day : null,
            DayOptions = dayOptions,
            UserSignupShiftIds = userSignupShiftIds,
            UserSignupStatuses = userSignupStatuses,
            Departments = departments,
            AllDepartments = allDepartments,
            ShowSignups = true,
            Sort = isUrgencySort ? "urgency" : "department",
            UrgencyRankedRotas = isUrgencySort
                ? RankRotas(departments.SelectMany(d => d.Rotas), filterDay.HasValue)
                : [],
            AllTags = allTags.OrderBy(t => t.Name, StringComparer.OrdinalIgnoreCase).ToList(),
            FilterTagIds = activeTagFilter,
            UserPreferredTagIds = request.UserTagPreferences.Select(t => t.ShiftTagId).ToHashSet(),
            MySignupCount = request.UserSignups.Count(s => s.Status is SignupStatus.Confirmed or SignupStatus.Pending),
            UserActiveSignups = request.UserActiveSignups,
            CoveragePies = coveragePies,
            ManageableDepartments = request.IsPrivileged
                ? await shiftManagement.GetManageableDepartmentsAsync(request.UserId, ct)
                : []
        };
    }

    /// <summary>
    /// Re-renders one row after a toggle, through the same <see cref="IShiftService.GetBrowseShiftsAsync"/> path as
    /// <see cref="BuildAsync"/> so its counts stay consistent.
    /// </summary>
    public async Task<(ShiftDisplayItem Item, bool IsSignedUp, SignupStatus? Status)?> BuildRowAsync(
        Guid shiftId, IEnumerable<(Guid ShiftId, SignupStatus Status)> userSignups, bool isPrivileged, CancellationToken ct)
    {
        var es = await burnSettings.GetActiveAsync(ct)
            ?? throw new InvalidOperationException("BuildRowAsync requires an active event.");

        var flags = ShiftBrowseQueryFlags.IncludeSignups;
        if (isPrivileged)
            flags |= ShiftBrowseQueryFlags.IncludeAdminOnly | ShiftBrowseQueryFlags.IncludeHidden;

        var shifts = await shiftManagement.GetBrowseShiftsAsync(
            new ShiftBrowseQuery(es.Id, null, null, null, flags), ct);
        // Null when the shift just left the browse set (filled, closed, a visibility race): the caller reloads
        // rather than 500s. Never .First() here.
        var urgent = shifts.FirstOrDefault(u => u.Shift.Id == shiftId);
        if (urgent is null) return null;
        var item = ShiftBrowseMapper.MapToDisplayItem(urgent);

        var (signedShiftIds, statuses) = ResolveActiveStatuses(userSignups);
        return (item, signedShiftIds.Contains(shiftId), statuses.GetValueOrDefault(shiftId));
    }

    /// <summary>
    /// Teams take turns: every team's neediest rota, then every team's second, and so on, most needed first within a
    /// turn, so a team without critical shifts is never buried under one with many. Full rotas come last.
    /// </summary>
    internal static List<RotaShiftGroup> RankRotas(IEnumerable<RotaShiftGroup> rotas, bool byOpenings = false)
    {
        double Need(RotaShiftGroup rota) => byOpenings ? rota.Shifts.Sum(s => s.RemainingSlots) : rota.MaxUrgencyScore;

        return rotas
            .GroupBy(r => r.Rota.TeamId)
            .SelectMany(team => team.OrderByDescending(Need).Select((rota, turn) => (Rota: rota, Turn: turn)))
            .OrderBy(r => r.Rota.Shifts.All(s => s.RemainingSlots == 0))
            .ThenBy(r => r.Turn)
            .ThenByDescending(r => Need(r.Rota))
            .Select(r => r.Rota)
            .ToList();
    }

    private static List<DayFilterOption> BuildDayOptions(IReadOnlyList<UrgentShiftInfo> allShifts, BurnSettingsInfo es) =>
        allShifts
            .GroupBy(u => u.Date)
            .OrderBy(g => g.Key)
            .Select(g =>
            {
                var first = g.First();
                return new DayFilterOption(g.Key, first.Period, BuildSubPeriodClassifier.Classify(first.Shift.DayOffset, es));
            })
            .ToList();

    /// <summary>Neediest department first, and neediest rota first within each.</summary>
    private static List<DepartmentShiftGroup> BuildDepartmentGroups(
        IReadOnlyList<UrgentShiftInfo> shifts, IReadOnlyDictionary<Guid, TeamInfo> teamsById) =>
        shifts
            .OrderByDescending(u => u.UrgencyScore)
            .GroupBy(u => u.Rota.TeamId)
            .Select(deptGroup =>
            {
                var team = teamsById.TryGetValue(deptGroup.Key, out var t) ? t : null;
                var deptName = team?.Name ?? string.Empty;
                var deptSlug = team?.Slug ?? string.Empty;
                return new DepartmentShiftGroup
                {
                    TeamId = deptGroup.Key,
                    TeamName = deptName,
                    TeamDescription = team?.Description,
                    Rotas = RankRotas(deptGroup
                        .GroupBy(u => u.Shift.RotaId)
                        .Select(rg => ShiftBrowseMapper.BuildRotaGroup(rg, deptName, deptSlug))
                        .OrderBy(r => r.Rota.Name, StringComparer.Ordinal))
                };
            })
            .OrderByDescending(d => d.Rotas.Max(r => r.MaxUrgencyScore))
            .ThenBy(d => d.TeamName, StringComparer.Ordinal)
            .ToList();

    private async Task<List<DepartmentOption>> GetDepartmentOptionsAsync(
        Guid? departmentId,
        IReadOnlyList<DepartmentShiftGroup> currentDepartments,
        Guid eventSettingsId, CancellationToken ct)
    {
        if (!departmentId.HasValue)
            return currentDepartments
                .OrderBy(d => d.TeamName, StringComparer.Ordinal)
                .Select(d => new DepartmentOption { TeamId = d.TeamId, Name = d.TeamName })
                .ToList();

        var depts = await shiftManagement.GetDepartmentsWithRotasAsync(eventSettingsId, ct);
        return depts
            .OrderBy(d => d.TeamName, StringComparer.Ordinal)
            .Select(d => new DepartmentOption { TeamId = d.TeamId, Name = d.TeamName })
            .ToList();
    }

    private static (LocalDate? From, LocalDate? To) ParseDateFilters(string? fromDate, string? toDate)
    {
        LocalDate? filterFromDate = null;
        LocalDate? filterToDate = null;

        if (!string.IsNullOrEmpty(fromDate) && LocalDatePattern.Iso.Parse(fromDate) is { Success: true } fromResult)
            filterFromDate = fromResult.Value;
        if (!string.IsNullOrEmpty(toDate) && LocalDatePattern.Iso.Parse(toDate) is { Success: true } toResult)
            filterToDate = toResult.Value;

        return (filterFromDate, filterToDate);
    }

    private static List<ShiftPeriod> ParseActivePeriods(IReadOnlyList<string>? periods, string? period)
    {
        var activePeriods = new List<ShiftPeriod>();
        foreach (var value in periods ?? [])
        {
            if (Enum.TryParse<ShiftPeriod>(value, true, out var parsed) &&
                Enum.IsDefined(parsed) && !activePeriods.Contains(parsed))
            {
                activePeriods.Add(parsed);
            }
        }

        if (activePeriods.Count == 0 && !string.IsNullOrEmpty(period) &&
            Enum.TryParse<ShiftPeriod>(period, true, out var parsedPeriod) && Enum.IsDefined(parsedPeriod))
        {
            activePeriods = [parsedPeriod];
        }

        return activePeriods;
    }

    /// <summary>
    /// Neediest first, with each promoted sub-team right after its parent: a family ranks by its neediest pie. Names
    /// break ties.
    /// </summary>
    internal static IReadOnlyList<DepartmentCoveragePie> OrderPiesGroupedByParent(
        IReadOnlyList<DepartmentCoveragePie> pies, Func<DepartmentCoveragePie, double> need) =>
        pies
            .GroupBy(p => p.ParentTeamId ?? p.TeamId)
            .OrderByDescending(family => family.Max(need))
            .ThenBy(family => family.First().ParentTeamName ?? family.First().TeamName, StringComparer.Ordinal)
            .SelectMany(family => family
                .OrderBy(p => p.IsSubTeam ? 1 : 0)
                .ThenByDescending(need)
                .ThenBy(p => p.TeamName, StringComparer.Ordinal))
            .ToList();
}
