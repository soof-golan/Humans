using Humans.Base.Configuration;
using Humans.Base.Interfaces;

namespace Humans.Web.Extensions.Infrastructure;

/// <summary>
/// Fills the <see cref="ConfigurationRegistry"/> the admin Configuration page reads. Shell
/// declares only the keys the host itself reads; every other key is declared by the section
/// that reads it, through <see cref="ISectionConfiguration"/>, and iterated here.
/// </summary>
internal static class ConfigurationMetadataExtensions
{
    internal static IServiceCollection AddConfigurationMetadata(
        this IServiceCollection services,
        IConfiguration configuration,
        ConfigurationRegistry? configRegistry)
    {
        if (configRegistry is not null)
        {
            // Host-owned. GitHub:* binds GitHubSettings in Shell's telemetry infrastructure and
            // four sections read it through that binding, so no one section owns the keys.
            configuration.GetRequiredSetting(configRegistry, "GitHub:Owner", "GitHub");
            configuration.GetRequiredSetting(configRegistry, "GitHub:Repository", "GitHub");
            configuration.GetRequiredSetting(configRegistry, "GitHub:AccessToken", "GitHub", isSensitive: true);

            // Host-owned: Shell's layouts read it to pick a stylesheet from wwwroot/css/palettes.
            configuration.GetOptionalSetting(configRegistry, "Branding:Palette", "Branding");
            // Host-owned: Shell's localizer factory reads it to pick a word list from Terminology/.
            configuration.GetOptionalSetting(configRegistry, "Branding:Terminology", "Branding");
            // Host-owned: Shell's layout shows full Admins the build's commit on the brand unless this is false.
            configuration.GetOptionalSetting(configRegistry, "Branding:ShowBuildHash", "Branding");

            // Host-owned: Shell's own Account/Login view reads DevAuth:Enabled.
            configuration.GetOptionalSetting(configRegistry, "DevAuth:Enabled", "Development");
            // Per-PR previews only, set by docker-entrypoint.sh; QA leaves it off.
            configuration.GetOptionalSetting(configRegistry, "DevAuth:AllowAdmin", "Development");

            foreach (var section in SectionDiscoveryExtensions.DiscoverImplementations<ISectionConfiguration>())
            {
                section.DeclareSettings(configuration, configRegistry);
            }
        }

        return services;
    }
}
