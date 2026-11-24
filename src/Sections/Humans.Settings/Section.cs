using Humans.Base.Authorization;
using Humans.Base.Hosting;
using Humans.Base.Interfaces;
using Humans.Base.Interfaces.Caching;
using Humans.Settings.Contracts;
using Humans.Settings.Data;
using Humans.Settings.Services;
using Humans.Settings.ViewComponents;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Humans.AuditLog.Contracts;

[assembly: Humans.Base.Demo.NoDemoStory("No demo story written yet.")]

namespace Humans.Settings;

public sealed class Section : ISection, ISectionAdminNav, ISectionChrome, ISectionFrameSources, ISectionNav,
    ISectionSettings
{
    public bool CanBeSwitchedOff => false;

    public void Register(IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton<ExternalLinks>();
        services.AddHostedService(sp => sp.GetRequiredService<ExternalLinks>());
        services.AddSingleton<IPrivacyPolicyLink>(sp => sp.GetRequiredService<ExternalLinks>());

        services.AddSingleton<SectionSwitches>();
        services.AddSingleton<ISectionSwitches>(sp => sp.GetRequiredService<SectionSwitches>());
        services.AddSingleton<IEventSettingsChangeListener>(sp => sp.GetRequiredService<SectionSwitches>());

        services.AddSingleton<IAuditActionContributor, SettingsAuditActions>();
        // Sentinel stays the pre-rename "system_settings": the history table was renamed too, so an existing database
        // reads an empty history. The sentinel must name a table that exists before this section's pending migrations.
        services.AddSectionDbContext<SettingsDbContext>(sentinelTable: "system_settings");

        services.AddSingleton<ISettingsRepository, Repository>();

        services.AddKeyedScoped<ISettingsWriteService, Service>(CachingSettingsService.InnerServiceKey);
        services.AddSingleton<CachingSettingsService>();
        services.AddSingleton<ISettingsWriteService>(sp => sp.GetRequiredService<CachingSettingsService>());
        services.AddSingleton<ISettingsService>(sp => sp.GetRequiredService<CachingSettingsService>());
        services.AddSingleton<IEventSettingsSeeding>(sp => sp.GetRequiredService<CachingSettingsService>());
        services.AddSingleton<IOrgTimeZone>(sp => sp.GetRequiredService<CachingSettingsService>());
        services.AddSingleton<ICacheStats>(sp => sp.GetRequiredService<CachingSettingsService>());
        services.AddSingleton<IHostedService>(sp => sp.GetRequiredService<CachingSettingsService>());

        services.AddScoped<ITerminologyEditService, TerminologyEditor>();
        services.AddHostedService<TerminologyEditsLoader>();
    }

    IEnumerable<AdminNavGroup> ISectionAdminNav.Groups() =>
    [
        new("Settings", [
            new("Event settings", "Settings", "Index", null, null, "fa-solid fa-calendar-days", PolicyNames.AdminOnly, Weight: 0)
        ])
    ];

    // Each only while an admin has set its address. The map sits where City Planning's own entry does, which an
    // organisation with an external map switches off; the wiki is last among the links.
    IEnumerable<MemberNavItem> ISectionNav.Items() =>
    [
        new("Nav_Map", Controller: "Map", Action: "Index", Weight: 40,
            Visible: (services, _) => services.GetRequiredService<ExternalLinks>().MapEmbedUrl is not null),
        new("Nav_Wiki", Controller: "Wiki", Action: "Index", Weight: 900,
            Visible: (services, _) => services.GetRequiredService<ExternalLinks>().WikiUrl is not null)
    ];

    IEnumerable<string> ISectionFrameSources.FrameSources(IServiceProvider services) =>
        services.GetRequiredService<ExternalLinks>().MapEmbedUrl is { } url ? [url] : [];

    IEnumerable<ChromeComponent> ISectionChrome.Components() =>
    [
        new(ChromeSlots.HeaderBrand, typeof(ActiveEventNameViewComponent)),
        new(ChromeSlots.UserMenu, typeof(SettingsUserMenuViewComponent), Weight: 10)
    ];

    IEnumerable<SettingsTab> ISectionSettings.Tabs() =>
    [
        new SettingsTab("event", "Settings_TabEvent", typeof(EventSettingsTabViewComponent), Weight: int.MinValue),
        // Last: every other tab is about the event, this one is about the words.
        new SettingsTab("terminology", "Settings_TabTerminology", typeof(TerminologySettingsTabViewComponent),
            PolicyNames.BoardOrAdmin, Weight: int.MaxValue)
    ];
}
