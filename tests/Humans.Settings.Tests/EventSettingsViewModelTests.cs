using System.ComponentModel.DataAnnotations;
using AwesomeAssertions;
using Humans.Settings.Contracts;
using Humans.Settings.Models;
using NodaTime;
using Xunit;

namespace Humans.Settings.Tests;

/// <summary>
/// Window order and the early-entry range are the service's rules (<c>ServiceTests</c>); the form only
/// binds and parses.
/// </summary>
public sealed class EventSettingsViewModelTests
{
    private static IReadOnlyList<ValidationResult> Validate(EventSettingsViewModel model)
    {
        List<ValidationResult> results = [];
        Validator.TryValidateObject(model, new ValidationContext(model), results, validateAllProperties: true);
        return results;
    }

    /// <summary>The defaults plus the `[Required]` fields the operator always fills in.</summary>
    private static EventSettingsViewModel FilledForm() => new()
    {
        EventName = "Nowhere 2026",
        GateOpeningDate = "2026-07-09",
    };

    [HumansFact]
    public void TheShippedDefaults_PassFullModelValidation()
    {
        Validate(FilledForm()).Should().BeEmpty();
    }

    private static EventSettingsInfo SavedRow() => new(
        Id: Guid.NewGuid(),
        EventName: "Nowhere 2026",
        Year: 2026,
        TimeZoneId: "Europe/Madrid",
        GateOpeningDate: new LocalDate(2026, 7, 9),
        BuildStartOffset: -25,
        EventEndOffset: 6,
        StrikeEndOffset: 9,
        EarlyEntryCapacity: new Dictionary<int, int> { [-14] = 50 },
        BarriosEarlyEntryAllocation: null,
        EarlyEntryClose: null,
        Status: EventSettingsStatus.Active);

    [HumansFact]
    public void IsOffSeason_RoundTripsThroughTheForm()
    {
        var form = EventSettingsFormMapper.ToViewModel(SavedRow() with { IsOffSeason = true });
        form.IsOffSeason.Should().BeTrue();

        var parsed = EventSettingsFormMapper.Parse(form);

        parsed.Success.Should().BeTrue();
        parsed.Settings!.IsOffSeason.Should().BeTrue();
    }

    [HumansFact]
    public void StrikeStartTime_RoundTripsThroughTheForm()
    {
        var form = EventSettingsFormMapper.ToViewModel(SavedRow() with { StrikeStartTime = new LocalTime(12, 0) });
        form.StrikeStartTime.Should().Be("12:00");

        EventSettingsFormMapper.Parse(form).Settings!.StrikeStartTime.Should().Be(new LocalTime(12, 0));
    }

    [HumansTheory]
    [InlineData("")]
    [InlineData(null)]
    public void Parse_NoStrikeStartTime_StrikeStartsNextDay(string? entered)
    {
        var form = FilledForm();
        form.StrikeStartTime = entered;

        var settings = EventSettingsFormMapper.Parse(form).Settings!;

        settings.StrikeStartTime.Should().BeNull();
        settings.FirstStrikeDayOffset.Should().Be(settings.EventEndOffset + 1);
    }

    [HumansFact]
    public void Parse_MalformedStrikeStartTime_IsRefused()
    {
        var form = FilledForm();
        form.StrikeStartTime = "noon";

        EventSettingsFormMapper.Parse(form).Success.Should().BeFalse();
    }

    [HumansFact]
    public void MapAddresses_RoundTripThroughTheForm()
    {
        var form = EventSettingsFormMapper.ToViewModel(SavedRow() with
        {
            MapEmbedUrl = "https://placement.example.org/burn-2026",
            MapSignInUrl = "https://api.placement.example.org/auth/ensure",
        });

        var parsed = EventSettingsFormMapper.Parse(form);

        parsed.Settings!.MapEmbedUrl.Should().Be("https://placement.example.org/burn-2026");
        parsed.Settings.MapSignInUrl.Should().Be("https://api.placement.example.org/auth/ensure");
    }

    /// <summary>Each year's burn has its own placement site; the map's sign-in server stays.</summary>
    [HumansFact]
    public void NextEvent_ClearsMapAddressKeepsSignIn()
    {
        var next = EventSettingsFormMapper.NextEvent(SavedRow() with
        {
            MapEmbedUrl = "https://placement.example.org/burn-2026",
            MapSignInUrl = "https://api.placement.example.org/auth/ensure",
        });

        next.MapEmbedUrl.Should().BeNull();
        next.MapSignInUrl.Should().Be("https://api.placement.example.org/auth/ensure");
    }

    [HumansFact]
    public void Parse_DerivesYearFromTheGateOpeningDate()
    {
        var form = EventSettingsFormMapper.ToViewModel(SavedRow());
        form.GateOpeningDate = "2027-07-08";

        var parsed = EventSettingsFormMapper.Parse(form);

        parsed.Success.Should().BeTrue();
        parsed.Settings!.Year.Should().Be(2027);
    }

    [HumansFact]
    public void ASavedRow_PreservesGlobalBuildStartAcrossAnUnrelatedEdit()
    {
        var saved = SavedRow();
        var form = EventSettingsFormMapper.ToViewModel(saved);
        form.EventName = "Nowhere 2026 (renamed)";

        var parsed = EventSettingsFormMapper.Parse(form);

        parsed.Success.Should().BeTrue();
        parsed.Settings!.EventName.Should().Be("Nowhere 2026 (renamed)");
        parsed.Settings.BuildStartOffset.Should().Be(saved.BuildStartOffset);
    }
}
