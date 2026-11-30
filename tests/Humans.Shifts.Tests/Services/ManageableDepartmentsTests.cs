using AwesomeAssertions;
using Humans.Base.Authorization;
using Humans.Base.Enums;
using Humans.Shifts.Services;
using Humans.Teams.Contracts;
using NodaTime;

namespace Humans.Shifts.Tests.Services;

/// <summary>Which teams the browse page's "Create shift" control offers; none hides it.</summary>
public class ManageableDepartmentsTests
{
    private static readonly TeamInfo Kitchen = Team("Kitchen");
    private static readonly TeamInfo Art = Team("Art");
    private static readonly TeamInfo Retired = Team("Retired", isActive: false);
    private static readonly TeamInfo Volunteers = Team("Volunteers", systemType: SystemTeamType.Volunteers);

    private static readonly IReadOnlyDictionary<Guid, TeamInfo> Teams =
        new[] { Kitchen, Art, Retired, Volunteers }.ToDictionary(t => t.Id);

    [HumansFact]
    public void PlainVolunteer_WithNoManageGrant_GetsNoTargets()
    {
        ShiftManagementService.SelectManageableDepartments([], Teams).Should().BeEmpty();
    }

    [HumansFact]
    public void Coordinator_GetsOnlyTheirOwnDepartment()
    {
        var targets = ShiftManagementService.SelectManageableDepartments(
            [new Owner(TeamOwner.Kind, Kitchen.Id)], Teams);

        targets.Should().Equal(Kitchen);
    }

    [HumansFact]
    public void Admin_GetsActiveNonSystemTeamsByName()
    {
        var everyTeam = Teams.Keys.Select(id => new Owner(TeamOwner.Kind, id))
            .Append(new Owner("Camp", Guid.NewGuid()));

        var targets = ShiftManagementService.SelectManageableDepartments(everyTeam, Teams);

        targets.Select(t => t.Name).Should().Equal("Art", "Kitchen");
    }

    private static TeamInfo Team(string name, bool isActive = true, SystemTeamType systemType = SystemTeamType.None) =>
        new(Guid.NewGuid(), name, null, name.ToLowerInvariant(),
            isActive, systemType != SystemTeamType.None, systemType, RequiresApproval: false,
            IsPublicPage: false, IsHidden: false, IsPromotedToDirectory: false, Instant.FromUnixTimeSeconds(0),
            Members: []);
}
