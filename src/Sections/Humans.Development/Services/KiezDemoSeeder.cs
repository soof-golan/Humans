using System.Diagnostics;
using Humans.Base.Enums;
using Humans.Budget.Contracts;
using Humans.Camps.Contracts;
using Humans.Consent.Contracts;
using Humans.Governance.Contracts;
using Humans.Shifts.Contracts;
using Humans.Teams.Contracts;
using Humans.Users.Contracts;
using NodaTime;

namespace Humans.Development.Services;

/// <summary>
/// Kiez Burn fork only: fills a deployment that already has its teams, rotas and shifts with made-up humans, team
/// memberships, shift signups, barrios and a budget, so a first look at the platform is not an empty one. Every human
/// it creates has a <c>demo-human-*@seed.local</c> address. Registered only when <c>DemoSeed:Enabled</c> is set; the
/// database is meant to be dropped before real use.
/// </summary>
internal sealed class KiezDemoSeeder(
    IAccountProvisioningService accountProvisioning,
    IProfileEditorService profileEditor,
    IUserEmailService userEmailService,
    IUserWrite userWrite,
    IAccountDeletionService accountDeletion,
    IConsentSubmission consentService,
    IMembershipCalculator membershipCalculator,
    ISystemTeamSync systemTeamSync,
    ITeamService teamService,
    ITeamSeeding teamSeeding,
    IShiftService shiftService,
    IShiftSignupSeeding shiftSignups,
    ICampService campService,
    ICampSeeding campSeeding,
    ICampRoleSeeding campRoleSeeding,
    IBudgetDemoSeeder budgetSeeder,
    IClock clock,
    ILogger<KiezDemoSeeder> logger)
{
    internal const string EmailPrefix = "demo-human-";
    internal const string EmailSuffix = "@seed.local";

    private const string BarrioEmailPrefix = "demo-barrio-";

    private const string FakeReason = "Demo human, seeded for the Kiez Burn preview";

    // The last few humans stay unmarked and unconsented so the onboarding review queue has something in it.
    private const int AwaitingReviewCount = 8;
    private const int MaxSeededSignupsPerShift = 8;

    private static readonly string[] BurnerNames =
    [
        "Glitzer", "Moosmutzel", "Funkenflug", "Captain Mate", "Späti", "Ringbahn", "Wolke Sieben", "Pfeffi",
        "Kiezkatze", "Staubfänger", "Lametta", "Dosenpfand", "Nachtigall", "Tante Emma", "Sternburg", "Konfetti",
        "Pusteblume", "Zuckerwatte", "Feuerkäfer", "Bassdrum", "Hängematte", "Kaktus", "Seifenblase", "Dreirad",
        "Regenbogen", "Lagerfeuer", "Zimtstern", "Fuchs", "Waldmeister", "Mondschein", "Kompass", "Trommelwirbel",
        "Knallfrosch", "Sonnendeck", "Gurke", "Limo", "Flamingo", "Brause", "Diskokugel", "Eule",
        "Stroboskop", "Wunderkerze", "Paprika", "Schnorchel", "Nebelhorn", "Kaleidoskop", "Brombeere", "Zeltstange",
        "Glühwurm", "Matsch", "Kolibri", "Feierabend", "Tamburin", "Wasserwaage", "Löwenzahn", "Bollerwagen",
        "Schmetterling", "Pfütze", "Mango", "Rakete", "Kuschelbär", "Sandsturm", "Akkuschrauber", "Polarlicht",
        "Honigbiene", "Kabeltrommel", "Sternschnuppe", "Mütze", "Lichterkette", "Tofu", "Karacho", "Wimpel",
    ];

    private static readonly string[] FirstNames =
    [
        "Alex", "Mara", "Jonas", "Leyla", "Finn", "Noor", "Robin", "Ida", "Emre", "Lotte", "Sam", "Yuki",
        "Milan", "Frieda", "Tariq", "Jule", "Nico", "Aylin", "Ben", "Carla", "Dima", "Elif", "Oskar", "Zoe",
    ];

    private static readonly string[] LastNames =
    [
        "Beispiel", "Muster", "Probe", "Vorlage", "Platzhalter", "Attrappe", "Entwurf", "Dummy", "Pappkamerad",
    ];

    private static readonly string[] Cities =
    [
        "Berlin", "Berlin", "Berlin", "Berlin", "Leipzig", "Hamburg", "Potsdam", "Dresden", "Amsterdam", "Copenhagen",
    ];

    private static readonly string[] Pronouns = ["she/her", "he/him", "they/them", "she/they", "he/they"];

    private static readonly string[] Bios =
    [
        "Demo human. Came for the effigy, stayed for the kitchen crew.",
        "Demo human. Builds things out of pallets and good intentions.",
        "Demo human. Will trade a shift for a decent coffee.",
        "Demo human. Third Kiez Burn, still can't pitch a tent.",
        "Demo human. Happiest at the gate at sunrise.",
        "Demo human. Collects moop and bad puns.",
        "Demo human. Lights, cables and a suspicious number of zip ties.",
        "Demo human. First burn. Very excited, slightly lost.",
    ];

    private static readonly BarrioSeed[] Barrios =
    [
        new("Späti am Rand", "Late-night kiosk with cold mate, warm benches and no opening hours.",
            [CampVibe.ChillOut, CampVibe.Games], 18, SpaceSize.Sqm300, SoundZone.Green, Approved: true),
        new("Bassgeflüster", "A small sound camp that takes its sunrise sets seriously.",
            [CampVibe.ElectronicMusic], 35, SpaceSize.Sqm800, SoundZone.Red, Approved: true),
        new("Teehaus Tiefenrausch", "Tea, cushions and long conversations. Sober space, shoes off.",
            [CampVibe.Sober, CampVibe.ChillOut, CampVibe.Wellness], 14, SpaceSize.Sqm300, SoundZone.Blue, Approved: true),
        new("Werkstatt Wunderbar", "Bring a broken thing, leave with a fixed thing or a better broken thing.",
            [CampVibe.Workshop, CampVibe.Lecture], 22, SpaceSize.Sqm450, SoundZone.Green, Approved: true),
        new("Queerbeet", "Garden-party energy, drag bingo and a very serious glitter station.",
            [CampVibe.Queer, CampVibe.LiveMusic], 28, SpaceSize.Sqm600, SoundZone.Yellow, Approved: true),
        new("Zirkus Zeitlos", "Juggling, acro and a stage that is open to anyone brave enough.",
            [CampVibe.LiveMusic, CampVibe.Workshop, CampVibe.Games], 40, SpaceSize.Sqm1000, SoundZone.Orange, Approved: true),
        new("Sauna Sonnenschein", "A wood-fired sauna, a cold bucket and a view of the lake.",
            [CampVibe.Wellness], 12, SpaceSize.Sqm150, SoundZone.Blue, Approved: false),
        new("Kiezküche Kollektiv", "Community kitchen: chop with us and eat with us.",
            [CampVibe.Workshop, CampVibe.ChillOut], 25, SpaceSize.Sqm450, SoundZone.Green, Approved: false),
    ];

    private readonly Random _rng = new(2027);

    public async Task<string> SeedAsync(Guid actorUserId, Action<string> progress, CancellationToken cancellationToken)
    {
        var existing = await userEmailService.GetUserIdsByEmailPrefixAndSuffixAsync(
            EmailPrefix, EmailSuffix, cancellationToken);
        if (existing.Count > 0)
            return $"Demo data is already present ({existing.Count} demo humans). Nothing changed.";

        if ((await campService.GetSettingsAsync(cancellationToken)).ActiveEventSettingsId is not { } eventSettingsId)
            return "There is no active event. Create and activate one under Settings first.";

        var summary = new List<string>();

        progress("Creating humans…");
        var humans = await SeedHumansAsync(actorUserId, cancellationToken);
        var crew = humans.Where(h => !h.AwaitingReview).ToList();
        summary.Add($"{humans.Count} humans ({humans.Count - crew.Count} awaiting onboarding review)");

        await RunPhaseAsync("team memberships", summary, progress, async () =>
        {
            var memberships = await SeedTeamMembershipsAsync(crew, cancellationToken);
            return $"{memberships} team memberships";
        });

        await RunPhaseAsync("shift signups", summary, progress, async () =>
        {
            var signups = await SeedSignupsAsync(eventSettingsId, crew, actorUserId, progress, cancellationToken);
            return $"{signups} shift signups";
        });

        await RunPhaseAsync("barrios", summary, progress, async () =>
        {
            var camps = await SeedBarriosAsync(eventSettingsId, crew, actorUserId, cancellationToken);
            return $"{camps} barrios";
        });

        await RunPhaseAsync("budget", summary, progress, async () =>
        {
            await budgetSeeder.SeedAsync(actorUserId, cancellationToken);
            return "a demo budget";
        });

        var message = $"Demo data seeded: {string.Join(", ", summary)}.";
        logger.LogInformation("Kiez demo seed finished: {Summary}", message);
        return message;
    }

    /// <summary>
    /// Undoes <see cref="SeedAsync"/>. Each demo human goes through the same cross-section erasure an expired account
    /// deletion runs, so no section keeps rows for them, and is then removed outright. The signup and user deletes
    /// require the current user to hold the full Admin role, so this runs inside the request. Audit entries,
    /// notifications and queued emails the seed caused are history and stay.
    /// </summary>
    public async Task<UnseedResult> UnseedAsync(
        Guid actorUserId, TimeSpan timeBudget, CancellationToken cancellationToken)
    {
        var summary = new List<string>();

        // By season year rather than by event: a season's year need not be its event's (an event named for one year
        // can open its gates in the next), and the seed may predate whichever event is active now.
        var thisYear = clock.GetCurrentInstant().InUtc().Year;
        var demoCampIds = new HashSet<Guid>();
        for (var year = thisYear - 1; year <= thisYear + 2; year++)
        {
            foreach (var camp in await campService.GetCampsForYearAsync(year, cancellationToken))
            {
                if (camp.ContactEmail.StartsWith(BarrioEmailPrefix, StringComparison.Ordinal)
                    && camp.ContactEmail.EndsWith(EmailSuffix, StringComparison.Ordinal))
                    demoCampIds.Add(camp.Id);
            }
        }

        foreach (var campId in demoCampIds)
            await campSeeding.DeleteCampForSeedAsync(campId, actorUserId, cancellationToken);
        summary.Add($"{demoCampIds.Count} barrios");

        var humanIds = await userEmailService.GetUserIdsByEmailPrefixAndSuffixAsync(
            EmailPrefix, EmailSuffix, cancellationToken);
        var humans = 0;
        if (humanIds.Count > 0)
        {
            var signups = await shiftSignups.DeleteAllForUsersAsync(humanIds, cancellationToken);
            summary.Add($"{signups} shift signups");

            // One at a time: erasure removes the address this method finds its humans by, so a human erased but not
            // yet deleted when a later one fails would be out of reach of the next run.
            var started = Stopwatch.GetTimestamp();
            foreach (var humanId in humanIds)
            {
                // An erasure can take many seconds on a small machine and all of this runs inside one request, so it
                // stops while the browser is still waiting and the page asks again.
                if (Stopwatch.GetElapsedTime(started) > timeBudget)
                {
                    var left = humanIds.Count - humans;
                    logger.LogInformation("Kiez demo unseed paused: {Removed} humans removed, {Left} left", humans, left);
                    return new($"Removing demo data… {left} demo humans left.", MoreToDo: true);
                }

                await accountDeletion.AnonymizeExpiredAccountAsync(humanId, cancellationToken);
                humans += await userWrite.DeleteUsersAsync([humanId], cancellationToken);
            }
        }
        summary.Add($"{humans} humans in this pass");

        var budget = await budgetSeeder.UnseedAsync(actorUserId, cancellationToken);

        var message = $"Demo data removed: {string.Join(", ", summary)}. {budget}";
        logger.LogInformation("Kiez demo unseed finished: {Summary}", message);
        return new(message, MoreToDo: false);
    }

    internal sealed record UnseedResult(string Message, bool MoreToDo);

    private async Task RunPhaseAsync(
        string name, List<string> summary, Action<string> progress, Func<Task<string>> phase)
    {
        progress($"Seeding {name}…");
        try
        {
            summary.Add(await phase());
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // One section refusing its fixtures should not cost the others theirs.
            logger.LogError(ex, "Kiez demo seed: {Phase} failed", name);
            summary.Add($"{name} FAILED (see logs)");
        }
    }

    private async Task<List<DemoHuman>> SeedHumansAsync(Guid actorUserId, CancellationToken cancellationToken)
    {
        var now = clock.GetCurrentInstant();
        var humans = new List<DemoHuman>(BurnerNames.Length);

        for (var i = 0; i < BurnerNames.Length; i++)
        {
            var id = Guid.NewGuid();
            var burnerName = BurnerNames[i];
            var awaitingReview = i >= BurnerNames.Length - AwaitingReviewCount;
            var createdAt = awaitingReview
                ? now.Minus(Duration.FromHours(_rng.Next(2, 96)))
                : now.Minus(Duration.FromDays(_rng.Next(20, 500)));
            var lastLoginAt = awaitingReview
                ? createdAt
                : now.Minus(Duration.FromDays(_rng.Next(0, 45))).Minus(Duration.FromHours(_rng.Next(0, 23)));

            var errors = await accountProvisioning.CreateAccountAsync(id, burnerName, createdAt, lastLoginAt);
            if (errors.Count > 0)
            {
                throw new InvalidOperationException(
                    $"Could not create demo human '{burnerName}': {string.Join(", ", errors)}");
            }

            var email = $"{EmailPrefix}{i:D3}{EmailSuffix}";
            var emailAddition = await userEmailService.AddVerifiedEmailAsync(id, email, cancellationToken);
            if (emailAddition.ErrorKey is not null)
                throw new InvalidOperationException($"Could not add {email}: {emailAddition.ErrorKey}");

            var save = await profileEditor.SaveProfileAsync(id, new ProfileSaveRequest(
                BurnerName: burnerName,
                FirstName: FirstNames[i % FirstNames.Length],
                LastName: LastNames[i % LastNames.Length],
                City: Cities[_rng.Next(Cities.Length)], CountryCode: null,
                Latitude: null, Longitude: null, PlaceId: null,
                Bio: Bios[_rng.Next(Bios.Length)],
                Pronouns: Pronouns[_rng.Next(Pronouns.Length)],
                ContributionInterests: null, BoardNotes: null,
                BirthdayMonth: _rng.Next(1, 13), BirthdayDay: _rng.Next(1, 29),
                EmergencyContactName: null, EmergencyContactPhone: null, EmergencyContactRelationship: null,
                NoPriorBurnExperience: awaitingReview,
                ProfilePictureData: null, ProfilePictureContentType: null, RemoveProfilePicture: false),
                cancellationToken);
            if (!save.Succeeded)
                throw new InvalidOperationException($"Demo human '{burnerName}' failed profile validation.");

            if (!awaitingReview)
            {
                await userWrite.MarkFakeAsync(id, actorUserId, FakeReason, cancellationToken);
                await SubmitMissingConsentsAsync(id);
                await systemTeamSync.SyncMembershipForUserAsync(id, SystemTeamType.Volunteers, cancellationToken);
            }

            humans.Add(new DemoHuman(id, burnerName, awaitingReview));
        }

        return humans;
    }

    private async Task SubmitMissingConsentsAsync(Guid userId)
    {
        var snapshot = await membershipCalculator.GetMembershipSnapshotAsync(userId);
        foreach (var versionId in snapshot.MissingConsentVersionIds)
        {
            await consentService.SubmitConsentAsync(
                userId, versionId, explicitConsent: true, ipAddress: "127.0.0.1", userAgent: nameof(KiezDemoSeeder));
        }
    }

    private async Task<int> SeedTeamMembershipsAsync(List<DemoHuman> crew, CancellationToken cancellationToken)
    {
        var now = clock.GetCurrentInstant();
        var teams = (await teamService.GetTeamsAsync(cancellationToken)).Values
            .Where(t => t.IsActive && !t.IsSystemTeam)
            .OrderBy(t => t.Name, StringComparer.Ordinal)
            .ToList();

        var memberships = 0;
        var coordinators = new HashSet<Guid>();
        foreach (var team in teams)
        {
            var alreadyIn = team.Members.Select(m => m.UserId).ToHashSet();
            var picks = crew.OrderBy(_ => _rng.Next()).Take(_rng.Next(4, 11)).ToList();
            for (var i = 0; i < picks.Count; i++)
            {
                if (!alreadyIn.Add(picks[i].Id))
                    continue;

                var role = i == 0 ? TeamMemberRole.Coordinator : TeamMemberRole.Member;
                await teamSeeding.AddSeededMemberAsync(
                    team.Id, picks[i].Id, role, now.Minus(Duration.FromDays(_rng.Next(5, 200))), cancellationToken);
                memberships++;
                if (role == TeamMemberRole.Coordinator)
                    coordinators.Add(picks[i].Id);
            }
        }

        foreach (var coordinatorId in coordinators)
        {
            await systemTeamSync.SyncMembershipForUserAsync(
                coordinatorId, SystemTeamType.Coordinators, cancellationToken);
        }

        return memberships;
    }

    private async Task<int> SeedSignupsAsync(
        Guid eventSettingsId, List<DemoHuman> crew, Guid actorUserId, Action<string> progress,
        CancellationToken cancellationToken)
    {
        var shifts = await shiftService.GetBrowseShiftsAsync(
            new ShiftBrowseQuery(
                eventSettingsId,
                Flags: ShiftBrowseQueryFlags.IncludeAdminOnly | ShiftBrowseQueryFlags.IncludeHidden),
            cancellationToken);

        var teams = await teamService.GetTeamsAsync(cancellationToken);
        var crewIds = crew.Select(h => h.Id).ToHashSet();
        var allCrewIds = crewIds.ToList();

        // A fill rate per team, so the staffing views show a spread from worrying to comfortable.
        var fillRates = new Dictionary<Guid, double>();
        var created = new List<(Guid SignupId, Guid UserId)>();
        var done = 0;

        foreach (var entry in shifts)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var teamId = entry.Rota.TeamId;
            if (!fillRates.TryGetValue(teamId, out var rate))
            {
                rate = 0.2 + (_rng.NextDouble() * 0.75);
                fillRates[teamId] = rate;
            }

            var teamCrew = teams.TryGetValue(teamId, out var team)
                ? team.Members.Select(m => m.UserId).Where(crewIds.Contains).ToList()
                : [];
            var candidates = teamCrew.Count >= 3 ? teamCrew : allCrewIds;

            var target = Math.Min(
                (int)Math.Round(entry.Shift.MaxVolunteers * rate) - entry.ConfirmedCount,
                MaxSeededSignupsPerShift);
            var tried = new HashSet<Guid>();
            for (var i = 0; i < target; i++)
            {
                var userId = candidates[_rng.Next(candidates.Count)];
                if (!tried.Add(userId))
                    continue;

                // Overlaps and capacity refuse quietly: the next pick fills the slot instead.
                var result = _rng.Next(5) == 0
                    ? await shiftSignups.VoluntellAsync(userId, entry.Shift.Id, actorUserId)
                    : await shiftSignups.SignUpAsync(
                        userId, entry.Shift.Id, actorUserId, ShiftSignupRequestFlags.Privileged);
                if (result is { Success: true, SignupId: { } signupId })
                    created.Add((signupId, userId));
            }

            done++;
            if (done % 50 == 0)
                progress($"Seeding shift signups… {done} of {shifts.Count} shifts");
        }

        // A few bails so the cancelled filters are not empty.
        foreach (var (signupId, userId) in created.OrderBy(_ => _rng.Next()).Take(15))
        {
            await shiftSignups.BailAsync(signupId, userId, "Demo: plans changed");
        }

        return created.Count;
    }

    private async Task<int> SeedBarriosAsync(
        Guid eventSettingsId, List<DemoHuman> crew, Guid actorUserId, CancellationToken cancellationToken)
    {
        var leadDefinitionId = await campRoleSeeding.GetDefinitionIdBySlugAsync(
            CampSeedRoles.CampLeadSlug, cancellationToken);
        if (leadDefinitionId is null)
        {
            await campRoleSeeding.SeedSystemRolesAsync(actorUserId, cancellationToken);
            leadDefinitionId = await campRoleSeeding.GetDefinitionIdBySlugAsync(
                CampSeedRoles.CampLeadSlug, cancellationToken);
        }

        var leads = crew.OrderBy(_ => _rng.Next()).Take(Barrios.Length).ToList();
        var created = 0;
        for (var i = 0; i < Barrios.Length; i++)
        {
            var barrio = Barrios[i];
            var lead = leads[i];

            var campId = await campSeeding.CreateCampForSeedAsync(
                lead.Id,
                barrio.Name,
                $"{BarrioEmailPrefix}{i:D2}{EmailSuffix}",
                "+49 30 0000000",
                isSwissCamp: false,
                timesAtNowhere: _rng.Next(0, 5),
                new CampSeasonData(
                    BlurbLong: $"{barrio.Blurb} (Demo barrio, made up for the Kiez Burn preview.)",
                    BlurbShort: barrio.Blurb,
                    Languages: "German, English",
                    AcceptingMembers: (YesNoMaybe)_rng.Next(3),
                    KidsWelcome: (YesNoMaybe)_rng.Next(3),
                    KidsVisiting: KidsVisitingPolicy.DaytimeOnly,
                    KidsAreaDescription: null,
                    HasPerformanceSpace: barrio.Vibes.Contains(CampVibe.LiveMusic)
                        ? PerformanceSpaceStatus.Yes
                        : PerformanceSpaceStatus.No,
                    PerformanceTypes: barrio.Vibes.Contains(CampVibe.LiveMusic) ? "Open stage, live music" : string.Empty,
                    Vibes: [.. barrio.Vibes],
                    AdultPlayspace: AdultPlayspacePolicy.No,
                    MemberCount: barrio.MemberCount,
                    SpaceRequirement: barrio.Space,
                    SoundZone: barrio.SoundZone,
                    ElectricalGrid: ElectricalGrid.Unknown),
                eventSettingsId,
                cancellationToken);
            created++;

            // Unapproved barrios stay Pending: that is the registration queue's demo content.
            if (!barrio.Approved)
                continue;

            var camp = await campService.GetCampByIdAsync(campId, cancellationToken);
            var season = camp?.GetSeasonForEvent(eventSettingsId);
            if (camp is null || season is null)
                continue;

            if (season.Status == CampSeasonStatus.Pending)
                await campSeeding.ApproveSeasonAsync(season.Id, actorUserId, "Demo seed", cancellationToken);

            if (leadDefinitionId is not null && !camp.IsLead(lead.Id))
            {
                await campSeeding.AddMemberAndAssignRoleInActiveSeasonAsync(
                    camp.Id, leadDefinitionId.Value, lead.Id, actorUserId, cancellationToken);
            }

            await systemTeamSync.SyncMembershipForUserAsync(lead.Id, SystemTeamType.BarrioLeads, cancellationToken);
        }

        return created;
    }

    private sealed record DemoHuman(Guid Id, string BurnerName, bool AwaitingReview);

    private sealed record BarrioSeed(
        string Name, string Blurb, CampVibe[] Vibes, int MemberCount, SpaceSize Space, SoundZone SoundZone,
        bool Approved);
}
