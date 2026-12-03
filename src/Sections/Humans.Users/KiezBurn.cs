using Humans.AuditLog.Contracts;
using Humans.Base.Configuration;
using Humans.Base.Interfaces;
using Humans.Users.Data.Repositories;
using Humans.Users.Jobs;
using Humans.Users.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Humans.Users;

/// <summary>
/// Kiez Burn fork: the parts of Users an admin can switch off on their own for the event
/// (<see cref="Humans.Base.Attributes.SectionPartAttribute"/>).
/// </summary>
internal static class UsersParts
{
    /// <summary>
    /// Members' medical conditions (GDPR Art. 9): the member's own page, its home to-do and profile link, and the
    /// audited reveal on someone else's profile. Kiez Burn collects no health data.
    /// </summary>
    public const string Medical = "Medical";
}

/// <summary>
/// Kiez Burn fork: the services behind the medical purge, legal names and the Discord prefill. Kept out of <see cref="Section"/> so upstream edits
/// to it merge cleanly; its <c>Register</c> calls this once.
/// </summary>
internal static class KiezBurnServices
{
    internal static void Register(IServiceCollection services)
    {
        services.AddScoped<MedicalConditionsPurge>();
        services.AddScoped<Services.LegalNameService>();
        services.AddSingleton<IAuditActionContributor, KiezBurnAuditActions>();

        services.AddOptions<DiscordPrefillOptions>().BindConfiguration(DiscordPrefillOptions.SectionName);
        services.AddHttpClient<DiscordClient>(client => client.Timeout = TimeSpan.FromSeconds(15));
        services.AddScoped<IDiscordAccounts, PortalDiscordAccounts>();
        services.AddScoped<DiscordPrefillService>();
        services.AddScoped<DiscordPrefillJob>();
    }
}

internal sealed class KiezBurnAuditActions : AuditActionContributor
{
    public static readonly AuditActionDefinition MedicalConditionsPurged =
        new("MedicalConditionsPurged", AuditKept.Forever, Verb: "purged the medical conditions of");

    // Entity "User" + the subject's id is what the member's own profile lists.
    public static readonly AuditActionDefinition LegalNameRevealed =
        new("LegalNameRevealed", AuditKept.Forever, Verb: "looked at the legal name of");

    // Also the marker that keeps the prefill to once per member, so it must be kept forever.
    public static readonly AuditActionDefinition DiscordPrefilled =
        new("DiscordPrefilled", AuditKept.Forever, Verb: "added the Discord handle of");
}

/// <summary>Clears every member's medical conditions, auditing each one. Never hands out the text.</summary>
internal sealed class MedicalConditionsPurge(IUserRepository repo, IAuditLogService auditLogService) : IApplicationService
{
    public async Task<IReadOnlyList<(Guid UserId, int Length)>> GetPendingAsync(CancellationToken ct = default) =>
        [.. (await repo.GetAllProfilesAsync(ct))
            .Where(p => !string.IsNullOrWhiteSpace(p.MedicalConditions))
            .Select(p => (p.UserId, p.MedicalConditions!.Length))];

    public async Task<int> PurgeAsync(Guid actorUserId, CancellationToken ct = default)
    {
        var purged = 0;
        foreach (var (userId, _) in await GetPendingAsync(ct))
        {
            if (await repo.GetByUserIdAsync(userId, ct) is not { } profile)
                continue;

            profile.MedicalConditions = null;
            await repo.UpdateAsync(profile, ct);
            await auditLogService.LogAsync(
                KiezBurnAuditActions.MedicalConditionsPurged, AuditSubjectTypes.User, userId,
                $"Medical conditions purged for user {userId}", actorUserId);
            purged++;
        }
        return purged;
    }
}

/// <summary>
/// Kiez Burn fork: Users' own data migrations, jobs and settings. Discovery finds every
/// <see cref="ISectionContribution"/> in the assembly, so these need no line in <see cref="Section"/>.
/// </summary>
internal sealed class KiezBurnContributions : ISectionDataMigrations, ISectionJobs, ISectionConfiguration
{
    IEnumerable<RecurringJobDescriptor> ISectionJobs.Jobs(IServiceProvider services)
    {
        var configured = DiscordPrefillOptions.IsConfigured(services.GetRequiredService<IConfiguration>());
        yield return new RecurringJobDescriptor(
            "users-discord-prefill", typeof(DiscordPrefillJob), configured ? "5 * * * *" : "");
    }

    void ISectionConfiguration.DeclareSettings(IConfiguration configuration, ConfigurationRegistry registry)
    {
        configuration.GetOptionalSetting(registry, DiscordPrefillOptions.GuildIdKey, "Users");
        configuration.GetOptionalSetting(registry, DiscordPrefillOptions.BotTokenKey, "Users", isSensitive: true);
        configuration.GetOptionalSetting(registry, DiscordPrefillOptions.AccountsDatabaseKey, "Users", isSensitive: true);
    }

    internal const string PurgeMedicalConditionsKey = "users.purge-medical-conditions";

    IEnumerable<DataMigration> ISectionDataMigrations.Migrations() =>
    [
        new(PurgeMedicalConditionsKey, "Users",
            "Clear every member's medical conditions (GDPR Art. 9): Kiez Burn collects no health data. "
            + "Each clear is audited; the text is never shown.",
            "This entry and MedicalConditionsPurge",
            StatusAsync, ApplyAsync),
    ];

    private static async Task<DataMigrationStatus> StatusAsync(IServiceProvider services, CancellationToken ct)
    {
        var pending = await services.GetRequiredService<MedicalConditionsPurge>().GetPendingAsync(ct);
        return new(["Member", "On file"],
            [.. pending.Select(p => (IReadOnlyList<string>)[p.UserId.ToString(), $"{p.Length} characters"])]);
    }

    private static Task<int> ApplyAsync(IServiceProvider services, Guid actorUserId, CancellationToken ct) =>
        services.GetRequiredService<MedicalConditionsPurge>().PurgeAsync(actorUserId, ct);
}
