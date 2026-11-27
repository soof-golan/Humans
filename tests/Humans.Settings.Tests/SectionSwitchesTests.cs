using AwesomeAssertions;
using Humans.Base.Interfaces;
using Humans.Settings.Contracts;
using Humans.Settings.Models;
using Humans.Settings.Services;
using Microsoft.Extensions.DependencyInjection;
using NodaTime;
using NSubstitute;
using TestContext = Xunit.TestContext;

namespace Humans.Settings.Tests;

public sealed class SectionSwitchesTests
{
    private readonly ISettingsService _settings = Substitute.For<ISettingsService>();

    private SectionSwitches BuildSut()
    {
        var services = new ServiceCollection();
        services.AddScoped(_ => _settings);
        return new SectionSwitches(
            services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(),
            _links, [new BuiltInMap()],
            Microsoft.Extensions.Logging.Abstractions.NullLogger<SectionSwitches>.Instance);
    }

    private readonly ExternalLinks _links = new(
        Substitute.For<IServiceScopeFactory>(),
        Microsoft.Extensions.Logging.Abstractions.NullLogger<ExternalLinks>.Instance);

    /// <summary>Stands in for the section that owns the built-in map; this test assembly is its "section".</summary>
    private sealed class BuiltInMap : IReplacedByExternalMap;

    private static readonly string BuiltInMapSection = SectionSwitchboard.SectionNameOf(typeof(BuiltInMap));

    private const string Map = "https://placement.example.org/burn-2027";

    /// <summary>
    /// One map, not two: the active event's map shows the nav entry, is allowed to be framed and switches the built-in
    /// one's section off; an edit clearing it brings all three back.
    /// </summary>
    [HumansFact]
    public async Task ActiveEventsMap_ReplacesBuiltInMap()
    {
        var ct = TestContext.Current.CancellationToken;
        _settings.GetActiveEventSettings().Returns(
            Event("Cantina") with { MapEmbedUrl = Map, MapSignInUrl = "https://api.placement.example.org/auth/ensure" },
            Event("Cantina"));
        var sut = BuildSut();
        using var provider = new ServiceCollection().AddSingleton(sut).BuildServiceProvider();
        var contributions = new KiezBurnContributions();
        var mapEntry = ((ISectionNav)contributions).Items().Single(item => string.Equals(item.Label, "Nav_Map", StringComparison.Ordinal));
        var user = new System.Security.Claims.ClaimsPrincipal();

        (await sut.GetSwitchedOffAsync(ct)).Should().BeEquivalentTo(["Cantina", BuiltInMapSection]);
        sut.MapSignInUrl.Should().Be("https://api.placement.example.org/auth/ensure");
        mapEntry.Visible!(provider, user).Should().BeTrue();
        ((ISectionFrameSources)contributions).FrameSources(provider).Should().Equal(Map);

        sut.EventSettingsChanged(Guid.NewGuid());

        (await sut.GetSwitchedOffAsync(ct)).Should().BeEquivalentTo(["Cantina"]);
        mapEntry.Visible!(provider, user).Should().BeFalse();
        ((ISectionFrameSources)contributions).FrameSources(provider).Should().BeEmpty();
    }

    [HumansFact]
    public async Task NoActiveEvent_HasNoMap()
    {
        _settings.GetActiveEventSettings().Returns((EventSettingsInfo?)null);
        _links.Set(ExternalLinks.LegacyMapEmbedUrlKey, Map);
        var sut = BuildSut();

        (await sut.GetSwitchedOffAsync(TestContext.Current.CancellationToken)).Should().BeEmpty();
        sut.MapEmbedUrl.Should().BeNull();
    }

    /// <summary>Until the data migration moves them, the app-wide addresses stand in for an active event's empty ones.</summary>
    [HumansFact]
    public async Task ActiveEventWithoutMap_FallsBackToLegacyAddresses()
    {
        _settings.GetActiveEventSettings().Returns(Event());
        _links.Set(ExternalLinks.LegacyMapEmbedUrlKey, Map);
        _links.Set(ExternalLinks.LegacyMapSignInUrlKey, "https://api.placement.example.org/auth/ensure");
        var sut = BuildSut();

        (await sut.GetSwitchedOffAsync(TestContext.Current.CancellationToken)).Should().BeEquivalentTo([BuiltInMapSection]);
        sut.MapEmbedUrl.Should().Be(Map);
        sut.MapSignInUrl.Should().Be("https://api.placement.example.org/auth/ensure");
    }

    [HumansFact]
    public void ActiveEventsOwnMap_WinsOverLegacyAppWideAddress()
    {
        _settings.GetActiveEventSettings().Returns(Event() with { MapEmbedUrl = Map });
        _links.Set(ExternalLinks.LegacyMapEmbedUrlKey, "https://old.example.org/map");

        BuildSut().MapEmbedUrl.Should().Be(Map);
    }

    /// <summary>Sign-in and the error pages ask too, and must render with the database down.</summary>
    [HumansFact]
    public async Task FailedRead_SwitchesNothingOff()
    {
        var ct = TestContext.Current.CancellationToken;
        _settings.GetActiveEventSettings()
            .Returns<EventSettingsInfo?>(_ => throw new IOException("database down"), _ => Event("Cantina"));
        var sut = BuildSut();

        (await sut.GetSwitchedOffAsync(ct)).Should().BeEmpty();
        (await sut.GetSwitchedOffAsync(ct)).Should().BeEquivalentTo(["Cantina"]);
    }

    private static EventSettingsInfo Event(params string[] switchedOff) => new(
        Id: Guid.NewGuid(),
        EventName: "Kiez Burn 2027",
        Year: 2027,
        TimeZoneId: "Europe/Berlin",
        GateOpeningDate: new LocalDate(2027, 6, 22),
        BuildStartOffset: -5,
        EventEndOffset: 6,
        StrikeEndOffset: 8,
        EarlyEntryCapacity: new Dictionary<int, int>(),
        BarriosEarlyEntryAllocation: null,
        EarlyEntryClose: null,
        SwitchedOffSections: switchedOff);

    [HumansFact]
    public async Task NoActiveEvent_SwitchesNothingOff()
    {
        _settings.GetActiveEventSettings().Returns((EventSettingsInfo?)null);

        (await BuildSut().GetSwitchedOffAsync(TestContext.Current.CancellationToken)).Should().BeEmpty();
    }

    [HumansFact]
    public async Task ActiveEventsList_IsMatchedIgnoringCase()
    {
        var ct = TestContext.Current.CancellationToken;
        _settings.GetActiveEventSettings().Returns(Event("Cantina", "Rideshare"));
        var sut = BuildSut();

        var first = await sut.GetSwitchedOffAsync(ct);
        await sut.GetSwitchedOffAsync(ct);

        first.Should().BeEquivalentTo(["Cantina", "Rideshare"]);
        first.Contains("cantina").Should().BeTrue();
        _settings.Received(1).GetActiveEventSettings();
    }

    /// <summary>The flush is what makes a saved form, or a different event going active, take effect.</summary>
    [HumansFact]
    public async Task AnEventSettingsWrite_FlushesTheList()
    {
        var ct = TestContext.Current.CancellationToken;
        _settings.GetActiveEventSettings().Returns(Event("Cantina"), Event());
        var sut = BuildSut();
        (await sut.GetSwitchedOffAsync(ct)).Should().BeEquivalentTo(["Cantina"]);

        sut.EventSettingsChanged(Guid.NewGuid());

        (await sut.GetSwitchedOffAsync(ct)).Should().BeEmpty();
    }

    /// <summary>The top nav asks for the name on every page; it must ride the read the switches already made.</summary>
    [HumansFact]
    public async Task TheActiveEventsName_ComesFromTheSameSingleRead()
    {
        var ct = TestContext.Current.CancellationToken;
        _settings.GetActiveEventSettings().Returns(Event("Cantina"));
        var sut = BuildSut();

        await sut.GetSwitchedOffAsync(ct);
        (await sut.GetActiveEventNameAsync(ct)).Should().Be("Kiez Burn 2027");
        (await sut.GetActiveEventNameAsync(ct)).Should().Be("Kiez Burn 2027");

        _settings.Received(1).GetActiveEventSettings();
    }

    [HumansFact]
    public async Task AnEventSettingsWrite_FlushesTheName()
    {
        var ct = TestContext.Current.CancellationToken;
        _settings.GetActiveEventSettings()
            .Returns(Event(), Event() with { EventName = "Renamed" });
        var sut = BuildSut();
        (await sut.GetActiveEventNameAsync(ct)).Should().Be("Kiez Burn 2027");

        sut.EventSettingsChanged(Guid.NewGuid());

        (await sut.GetActiveEventNameAsync(ct)).Should().Be("Renamed");
    }

    [HumansFact]
    public async Task NoActiveEvent_CachesNoName()
    {
        var ct = TestContext.Current.CancellationToken;
        _settings.GetActiveEventSettings().Returns((EventSettingsInfo?)null);
        var sut = BuildSut();

        (await sut.GetActiveEventNameAsync(ct)).Should().BeNull();
        (await sut.GetActiveEventNameAsync(ct)).Should().BeNull();

        _settings.Received(1).GetActiveEventSettings();
    }

    [HumansFact]
    public async Task FailedRead_NameIsNotCached()
    {
        var ct = TestContext.Current.CancellationToken;
        _settings.GetActiveEventSettings()
            .Returns<EventSettingsInfo?>(_ => throw new IOException("database down"), _ => Event());
        var sut = BuildSut();

        (await sut.GetActiveEventNameAsync(ct)).Should().BeNull();
        (await sut.GetActiveEventNameAsync(ct)).Should().Be("Kiez Burn 2027");
    }

    [HumansFact]
    public void Form_RoundTripsListSortedDeduplicated()
    {
        var model = EventSettingsFormMapper.ToViewModel(Event("Rideshare", "Cantina"));
        model.SwitchedOffSections.Add("Cantina");

        var parsed = EventSettingsFormMapper.Parse(model);

        parsed.Success.Should().BeTrue();
        parsed.Settings!.SwitchedOffSections.Should().Equal("Cantina", "Rideshare");
    }

    [HumansFact]
    public void TheNextEvent_StartsWithThePreviousEventsList()
    {
        EventSettingsFormMapper.NextEvent(Event("Cantina")).SwitchedOffSections.Should().Equal("Cantina");
    }
}
