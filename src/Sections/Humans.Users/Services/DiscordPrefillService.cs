using Humans.AuditLog.Contracts;
using Humans.Base.Interfaces;
using Humans.Users.Contracts;
using Humans.Users.Data;
using Humans.Users.Data.Repositories;
using Humans.Users.Jobs;
using NodaTime;

namespace Humans.Users.Services;

/// <summary>
/// Adds the handle of a member's linked Discord account when they list none. Once per member, ever: the audit entry is the
/// marker, so someone who removes the handle does not get it back.
/// </summary>
internal sealed class DiscordPrefillService(
    IUserService users,
    IUserRepository repository,
    IUserInfoSliceRefresher refresher,
    IDiscordAccounts accounts,
    DiscordClient discord,
    IAuditViewerService audit,
    IAuditLogService auditLog,
    ILogger<DiscordPrefillService> logger,
    IClock clock) : IApplicationService
{
    public async Task<int> PrefillAsync(CancellationToken ct = default)
    {
        // The marker before any lookup: a member already handled is not looked up again.
        var candidates = new List<UserInfo>();
        foreach (var user in (await users.GetAllUserInfosAsync(ct)).Where(IsCandidate))
        {
            if (!await WasPrefilledAsync(user, ct))
                candidates.Add(user);
        }
        if (candidates.Count == 0)
            return 0;

        var ids = await accounts.FindIdsAsync([.. candidates.SelectMany(u => u.AllVerifiedEmails)], ct);

        var filled = 0;
        foreach (var user in candidates)
        {
            string? handle;
            try
            {
                handle = await FindHandleAsync(user, ids, ct);
            }
            catch (HttpRequestException ex) when ((int?)ex.StatusCode >= 500)
            {
                // Possibly this one account only, so the rest still get their turn; the next run retries it.
                logger.LogWarning(ex, "Discord lookup failed for user {UserId}", user.Id);
                continue;
            }

            if (handle is null)
                continue;

            await AddAsync(user, handle, ct);
            filled++;
        }
        return filled;
    }

    private static bool IsCandidate(UserInfo user) =>
        user is { State: UserState.Active, IsFake: false, IsTombstone: false, IsDeletionPending: false, Profile: { } profile }
        && profile.ContactFields.All(f => f.FieldType != ContactFieldType.Discord);

    private async Task<bool> WasPrefilledAsync(UserInfo user, CancellationToken ct)
    {
        foreach (var id in user.AllUserIds)
        {
            var entries = await audit.GetFilteredAsync(
                AuditSubjectTypes.User, id, null, [KiezBurnAuditActions.DiscordPrefilled.Name], 1, ct: ct);
            if (entries.Count > 0)
                return true;
        }
        return false;
    }

    private async Task<string?> FindHandleAsync(
        UserInfo user, IReadOnlyDictionary<string, string> ids, CancellationToken ct)
    {
        foreach (var email in user.AllVerifiedEmails)
        {
            if (ids.TryGetValue(email, out var id) && await discord.FindUsernameAsync(id, ct) is { Length: > 0 } handle)
                return handle;
        }
        return null;
    }

    private async Task AddAsync(UserInfo user, string handle, CancellationToken ct)
    {
        var now = clock.GetCurrentInstant();
        var field = new ContactField
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            FieldType = ContactFieldType.Discord,
            Value = handle,
            // Narrower than the form's default: the member has not chosen to show it.
            Visibility = ContactFieldVisibility.MyTeams,
            DisplayOrder = user.Profile!.ContactFields.Select(f => f.DisplayOrder + 1).DefaultIfEmpty().Max(),
            CreatedAt = now,
            UpdatedAt = now
        };

        // Not SaveContactFieldsAsync: that replaces the member's whole list.
        await repository.BatchSaveAsync([field], [], [], ct);

        // Past the write the audit marker must follow, whatever happens to the run. It must not hold the handle: the
        // audit log outlives erasure.
        await auditLog.LogAsync(
            KiezBurnAuditActions.DiscordPrefilled, AuditSubjectTypes.User, user.Id,
            "Discord handle added to the profile", nameof(DiscordPrefillJob));
        await refresher.RefreshAsync(user.Id, CancellationToken.None);
    }
}
