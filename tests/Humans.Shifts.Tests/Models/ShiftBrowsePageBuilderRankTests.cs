using AwesomeAssertions;
using Humans.Shifts.Models;

namespace Humans.Shifts.Tests.Models;

/// <summary>Teams take turns in the ranked list, so a critical team cannot bury the others.</summary>
public class ShiftBrowsePageBuilderRankTests
{
    private static readonly Guid Gate = Guid.NewGuid();
    private static readonly Guid Art = Guid.NewGuid();

    private static RotaShiftGroup Group(string name, Guid teamId, double score, int remaining = 1) => new()
    {
        Rota = UrgentShiftFixtures.Rota(id: Guid.NewGuid(), name: name, teamId: teamId),
        MaxUrgencyScore = score,
        Shifts = [new ShiftDisplayItem { RemainingSlots = remaining }],
    };

    private static IEnumerable<string> Names(IEnumerable<RotaShiftGroup> rotas) => rotas.Select(r => r.Rota.Name);

    [HumansFact]
    public void EveryTeam_AppearsBeforeAnyTeamsSecondRota()
    {
        var ranked = ShiftBrowsePageBuilder.RankRotas(
        [
            Group("Gate 1", Gate, 900),
            Group("Gate 2", Gate, 1000),
            Group("Gate 3", Gate, 800),
            Group("Art 1", Art, 2),
            Group("Art 2", Art, 1),
        ]);

        Names(ranked).Should().Equal("Gate 2", "Art 1", "Gate 1", "Art 2", "Gate 3");
    }

    [HumansFact]
    public void FullRota_SinksBelowEveryOpenOne()
    {
        var ranked = ShiftBrowsePageBuilder.RankRotas(
        [
            Group("Art full", Art, 0, remaining: 0),
            Group("Gate 1", Gate, 10),
            Group("Gate 2", Gate, 5),
        ]);

        Names(ranked).Should().Equal("Gate 1", "Gate 2", "Art full");
    }

    [HumansFact]
    public void ByOpenings_RanksTurnsOnOpenSlots()
    {
        var ranked = ShiftBrowsePageBuilder.RankRotas(
        [
            Group("Gate 1", Gate, 100, remaining: 1),
            Group("Gate 2", Gate, 1, remaining: 9),
            Group("Art 1", Art, 1, remaining: 2),
        ], byOpenings: true);

        Names(ranked).Should().Equal("Gate 2", "Art 1", "Gate 1");
    }
}
