using Humans.Base.Authorization;
using Humans.Base.Hosting;
using Humans.Base.Interfaces;
using Humans.Settings.Contracts;
using Humans.Settings.Services;
using Humans.Settings.ViewComponents;
using Microsoft.Extensions.DependencyInjection;

namespace Humans.Settings;

/// <summary>
/// Kiez Burn fork: the services behind section switches, external links and terminology edits. Kept out of
/// <see cref="Section"/> so upstream edits to it merge cleanly; its <c>Register</c> calls this once.
/// </summary>
internal static class KiezBurnServices
{
    internal static void Register(IServiceCollection services)
    {
        services.AddSingleton<ExternalLinks>();
        services.AddHostedService(sp => sp.GetRequiredService<ExternalLinks>());
        services.AddSingleton<IPrivacyPolicyLink>(sp => sp.GetRequiredService<ExternalLinks>());

        services.AddSingleton<SectionSwitches>();
        services.AddSingleton<ISectionSwitches>(sp => sp.GetRequiredService<SectionSwitches>());
        services.AddSingleton<IEventSettingsChangeListener>(sp => sp.GetRequiredService<SectionSwitches>());

        services.AddScoped<ITerminologyEditService, TerminologyEditor>();
        services.AddHostedService<TerminologyEditsLoader>();
    }
}

/// <summary>
/// Kiez Burn fork: Settings' own nav, chrome and tab contributions. Discovery finds every
/// <see cref="ISectionContribution"/> in the assembly, so these need no line in <see cref="Section"/>.
/// </summary>
internal sealed class KiezBurnContributions
    : ISectionNav, ISectionFrameSources, ISectionChrome, ISectionSettings, ISectionDataMigrations
{
    // Each only while its address is set: the map on the active event, the wiki app-wide. The map sits where City
    // Planning's own entry does, which an event with an external map switches off; the wiki is last among the links.
    IEnumerable<MemberNavItem> ISectionNav.Items() =>
    [
        new("Nav_Map", Controller: "Map", Action: "Index", Weight: 40,
            Visible: (services, _) => services.GetRequiredService<SectionSwitches>().MapEmbedUrl is not null),
        new("Nav_Wiki", Controller: "Wiki", Action: "Index", Weight: 900,
            Visible: (services, _) => services.GetRequiredService<ExternalLinks>().WikiUrl is not null),
        // The Tour section lists itself for signed-out visitors only; Kiez Burn's tour is for members too.
        new("Tour", Controller: "Tour", Action: "Index", Weight: 1000,
            Visible: (_, user) => user.Identity?.IsAuthenticated == true)
    ];

    IEnumerable<string> ISectionFrameSources.FrameSources(IServiceProvider services) =>
        services.GetRequiredService<SectionSwitches>().MapEmbedUrl is { } url ? [url] : [];

    IEnumerable<ChromeComponent> ISectionChrome.Components() =>
        [new(ChromeSlots.HeaderBrand, typeof(ActiveEventNameViewComponent))];

    // Last: every other tab is about the event, this one is about the words.
    IEnumerable<SettingsTab> ISectionSettings.Tabs() =>
    [
        new SettingsTab("terminology", "Settings_TabTerminology", typeof(TerminologySettingsTabViewComponent),
            PolicyNames.BoardOrAdmin, Weight: int.MaxValue)
    ];

    internal const string MapAddressesKey = "settings.map-addresses-to-active-event";

    IEnumerable<DataMigration> ISectionDataMigrations.Migrations() =>
    [
        new(MapAddressesKey, "Settings",
            "Copy the app-wide map and map sign-in addresses onto the active event, then clear the app-wide ones. "
            + "An address the event already has is kept.",
            "ExternalLinks' legacy map keys and the fallback to them in SectionSwitches",
            MapAddressesStatusAsync, ApplyMapAddressesAsync),
    ];

    private static async Task<DataMigrationStatus> MapAddressesStatusAsync(IServiceProvider services, CancellationToken ct)
    {
        var settings = services.GetRequiredService<ISettingsService>();
        var active = settings.GetActiveEventSettings();
        var (map, signIn) = await LegacyMapAddressesAsync(settings, ct);

        var rows = new List<IReadOnlyList<string>>();
        if (map is not null)
            rows.Add(["Map address", map, active?.EventName ?? "(no active event)", active?.MapEmbedUrl ?? "(empty)"]);
        if (signIn is not null)
            rows.Add(["Map sign-in address", signIn, active?.EventName ?? "(no active event)", active?.MapSignInUrl ?? "(empty)"]);
        return new(["Address", "App-wide value", "Active event", "Event's value now"], rows);
    }

    private static async Task<int> ApplyMapAddressesAsync(IServiceProvider services, Guid actorUserId, CancellationToken ct)
    {
        var settings = services.GetRequiredService<ISettingsWriteService>();

        // Nowhere to put them: they stay pending, and keep standing in, until an event is made active.
        if (settings.GetActiveEventSettings() is not { } active)
            return 0;

        var (map, signIn) = await LegacyMapAddressesAsync(settings, ct);
        var moved = active with
        {
            MapEmbedUrl = active.MapEmbedUrl ?? map,
            MapSignInUrl = active.MapSignInUrl ?? signIn,
        };
        if (moved != active)
        {
            var saved = await settings.SaveEventSettingsAsync(moved, actorUserId, ct);
            if (!saved.Succeeded)
                throw new InvalidOperationException(saved.ErrorMessage);
        }

        var links = services.GetRequiredService<ExternalLinks>();
        var cleared = 0;
        foreach (var (key, value) in new[] { (ExternalLinks.LegacyMapEmbedUrlKey, map), (ExternalLinks.LegacyMapSignInUrlKey, signIn) })
        {
            if (value is null)
                continue;
            await settings.SetValueAsync(key, string.Empty, ct);
            links.Set(key, null);
            cleared++;
        }
        return cleared;
    }

    private static async Task<(string? Map, string? SignIn)> LegacyMapAddressesAsync(
        ISettingsService settings, CancellationToken ct) =>
        (NonBlank(await settings.GetValueAsync(ExternalLinks.LegacyMapEmbedUrlKey, ct)),
            NonBlank(await settings.GetValueAsync(ExternalLinks.LegacyMapSignInUrlKey, ct)));

    private static string? NonBlank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;
}
