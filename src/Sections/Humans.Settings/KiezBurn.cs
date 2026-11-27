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
internal sealed class KiezBurnContributions : ISectionNav, ISectionFrameSources, ISectionChrome, ISectionSettings
{
    // Each only while an admin has set its address. The map sits where City Planning's own entry does, which an
    // organisation with an external map switches off; the wiki is last among the links.
    IEnumerable<MemberNavItem> ISectionNav.Items() =>
    [
        new("Nav_Map", Controller: "Map", Action: "Index", Weight: 40,
            Visible: (services, _) => services.GetRequiredService<ExternalLinks>().MapEmbedUrl is not null),
        new("Nav_Wiki", Controller: "Wiki", Action: "Index", Weight: 900,
            Visible: (services, _) => services.GetRequiredService<ExternalLinks>().WikiUrl is not null),
        // The Tour section lists itself for signed-out visitors only; Kiez Burn's tour is for members too.
        new("Tour", Controller: "Tour", Action: "Index", Weight: 1000,
            Visible: (_, user) => user.Identity?.IsAuthenticated == true)
    ];

    IEnumerable<string> ISectionFrameSources.FrameSources(IServiceProvider services) =>
        services.GetRequiredService<ExternalLinks>().MapEmbedUrl is { } url ? [url] : [];

    IEnumerable<ChromeComponent> ISectionChrome.Components() =>
        [new(ChromeSlots.HeaderBrand, typeof(ActiveEventNameViewComponent))];

    // Last: every other tab is about the event, this one is about the words.
    IEnumerable<SettingsTab> ISectionSettings.Tabs() =>
    [
        new SettingsTab("terminology", "Settings_TabTerminology", typeof(TerminologySettingsTabViewComponent),
            PolicyNames.BoardOrAdmin, Weight: int.MaxValue)
    ];
}
