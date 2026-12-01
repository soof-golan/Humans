using AwesomeAssertions;
using Humans.Shifts.Contracts;
using Humans.Shifts.Models;
using NodaTime;
using Humans.Shifts.Services;
using Xunit;

namespace Humans.Shifts.Tests.Models;

public sealed class ShiftFilterResolverTests
{
    [HumansFact]
    public void Period_NotSet_DatesAreActive()
    {
        var (start, end) = ShiftFilterResolver.Resolve(
            period: null,
            filterStartDate: new LocalDate(2026, 7, 7),
            filterEndDate: new LocalDate(2026, 7, 12));

        start.Should().Be(new LocalDate(2026, 7, 7));
        end.Should().Be(new LocalDate(2026, 7, 12));
    }

    [HumansFact]
    public void Period_Set_DatesNulledOut()
    {
        var (start, end) = ShiftFilterResolver.Resolve(
            period: ShiftPeriod.Event,
            filterStartDate: new LocalDate(2026, 7, 7),
            filterEndDate: new LocalDate(2026, 7, 12));

        start.Should().BeNull();
        end.Should().BeNull();
    }

    [HumansFact]
    public void Nothing_Set_ReturnsNullNull()
    {
        var (start, end) = ShiftFilterResolver.Resolve(
            period: null,
            filterStartDate: null,
            filterEndDate: null);

        start.Should().BeNull();
        end.Should().BeNull();
    }

    [HumansFact]
    public void ResolvePeriodRange_Build_ReturnsBuildWindow()
    {
        // Gate opens 2026-07-09; BuildStartOffset = -7; EventEndOffset = 4; StrikeEndOffset = 6
        // Build = gate-7 .. gate-1
        var es = MakeEventSettings(gate: new LocalDate(2026, 7, 9), buildStart: -7, eventEnd: 4, strikeEnd: 6);
        var (from, to) = ShiftFilterResolver.ResolvePeriodRange(ShiftPeriod.Build, es);
        from.Should().Be(new LocalDate(2026, 7, 2));
        to.Should().Be(new LocalDate(2026, 7, 8));
    }

    [HumansFact]
    public void ResolvePeriodRange_Event_ReturnsEventWindow()
    {
        var es = MakeEventSettings(gate: new LocalDate(2026, 7, 9), buildStart: -7, eventEnd: 4, strikeEnd: 6);
        var (from, to) = ShiftFilterResolver.ResolvePeriodRange(ShiftPeriod.Event, es);
        from.Should().Be(new LocalDate(2026, 7, 9));
        to.Should().Be(new LocalDate(2026, 7, 13));
    }

    [HumansFact]
    public void ResolvePeriodRange_Strike_ReturnsStrikeWindow()
    {
        var es = MakeEventSettings(gate: new LocalDate(2026, 7, 9), buildStart: -7, eventEnd: 4, strikeEnd: 6);
        var (from, to) = ShiftFilterResolver.ResolvePeriodRange(ShiftPeriod.Strike, es);
        from.Should().Be(new LocalDate(2026, 7, 14));
        to.Should().Be(new LocalDate(2026, 7, 15));
    }

    [HumansFact]
    public void ResolvePeriodRange_StrikeTime_StrikeTakesLastDay()
    {
        var es = MakeEventSettings(gate: new LocalDate(2026, 7, 9), buildStart: -7, eventEnd: 4, strikeEnd: 6)
            with { StrikeStartTime = new LocalTime(12, 0) };

        ShiftFilterResolver.ResolvePeriodRange(ShiftPeriod.Strike, es).From.Should().Be(new LocalDate(2026, 7, 13));
        ShiftFilterResolver.ResolvePeriodRange(ShiftPeriod.Event, es).To.Should().Be(new LocalDate(2026, 7, 13));
    }

    [HumansTheory]
    [InlineData(4, 11, false, ShiftPeriod.Event)]
    [InlineData(4, 12, false, ShiftPeriod.Strike)]
    [InlineData(4, 15, false, ShiftPeriod.Strike)]
    [InlineData(4, 0, true, ShiftPeriod.Event)]
    [InlineData(3, 20, false, ShiftPeriod.Event)]
    [InlineData(5, 8, false, ShiftPeriod.Strike)]
    [InlineData(-1, 12, false, ShiftPeriod.Build)]
    public void ResolveShiftPeriod_StrikeTime_SplitsLastDay(
        int dayOffset, int startHour, bool isAllDay, ShiftPeriod expected)
    {
        var es = MakeEventSettings(gate: new LocalDate(2026, 7, 9), buildStart: -7, eventEnd: 4, strikeEnd: 6)
            with { StrikeStartTime = new LocalTime(12, 0) };

        Humans.Shifts.Domain.Shift.ResolveShiftPeriod(dayOffset, new LocalTime(startHour, 0), isAllDay, es)
            .Should().Be(expected);
    }

    [HumansFact]
    public void ResolveShiftPeriod_NoStrikeTime_LastDayIsEvent()
    {
        var es = MakeEventSettings(gate: new LocalDate(2026, 7, 9), buildStart: -7, eventEnd: 4, strikeEnd: 6);

        Humans.Shifts.Domain.Shift.ResolveShiftPeriod(4, new LocalTime(23, 0), false, es).Should().Be(ShiftPeriod.Event);
    }

    [HumansFact]
    public void ResolvePeriodRange_NoPeriod_ReturnsWholeEventWindow()
    {
        var es = MakeEventSettings(gate: new LocalDate(2026, 7, 9), buildStart: -7, eventEnd: 4, strikeEnd: 6);
        var (from, to) = ShiftFilterResolver.ResolvePeriodRange(null, es);
        from.Should().Be(new LocalDate(2026, 7, 2));
        to.Should().Be(new LocalDate(2026, 7, 15));
    }

    // Only the four calendar scalars ResolvePeriodRange reads are meaningful here;
    // the rest are filled with inert defaults.
    private static BurnSettingsInfo MakeEventSettings(LocalDate gate, int buildStart, int eventEnd, int strikeEnd) =>
        new(
            Id: Guid.NewGuid(),
            EventName: "Test Burn",
            Year: gate.Year,
            TimeZoneId: "Europe/Madrid",
            GateOpeningDate: gate,
            BuildStartOffset: buildStart,
            EventEndOffset: eventEnd,
            StrikeEndOffset: strikeEnd,
            FirstCrewStartOffset: buildStart,
            SetupWeekStartOffset: buildStart,
            PreEventWeekStartOffset: buildStart,
            FinishingWeekendStartOffset: buildStart,
            EarlyEntryCapacity: new Dictionary<int, int>(),
            BarriosEarlyEntryAllocation: null,
            EarlyEntryClose: null,
            IsShiftBrowsingOpen: false);
}
