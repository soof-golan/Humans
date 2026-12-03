using Humans.AuditLog.Contracts;
using Humans.Base.Interfaces;
using Humans.Users.Contracts;
using Humans.Users.Data;
using Humans.Users.Data.Repositories;
using Humans.Users.Jobs;
using NodaTime;

namespace Humans.Users.Services;

/// <summary>
/// Adds the handle of a member's linked Discord account when they list none. Once per member, ever: the audit entry is
/// the marker, so someone who removes the handle does not get it back.
/// </summary>
internal sealed class DiscordPrefillService(
    IUserService users,
    IUserRepository repository,
    IUserInfoSliceRefresher refresher,
    IDiscordHandles handles,
    IAuditViewerService audit,
    IAuditLogService auditLog,
    IClock clock) : IApplicationService
{
    public async Task PrefillAsync(CancellationToken ct = default)
    {
        var prefilled = (await audit.GetFilteredAsync(
                AuditSubjectTypes.User, null, null, [KiezBurnAuditActions.DiscordPrefilled.Name], int.MaxValue, ct: ct))
            .Select(e => e.EntityId)
            .ToHashSet();

        foreach (var user in await users.GetAllUserInfosAsync(ct))
        {
            if (IsCandidate(user)
                && !user.AllUserIds.Any(prefilled.Contains)
                && await handles.FindAsync(user.AllVerifiedEmails, ct) is { } handle)
                await AddAsync(user, handle, ct);
        }
    }

    private static bool IsCandidate(UserInfo user) =>
        user is { State: UserState.Active, IsFake: false, IsTombstone: false, IsDeletionPending: false, Profile: { } profile }
        && profile.ContactFields.All(f => f.FieldType != ContactFieldType.Discord);

    private async Task AddAsync(UserInfo user, string handle, CancellationToken ct)
    {
        var now = clock.GetCurrentInstant();
        // Not SaveContactFieldsAsync: that replaces the member's whole list.
        await repository.BatchSaveAsync(
            [
                new ContactField
                {
                    Id = Guid.NewGuid(),
                    UserId = user.Id,
                    FieldType = ContactFieldType.Discord,
                    Value = handle,
                    // Narrower than the form's default: the member has not chosen to show it.
                    Visibility = ContactFieldVisibility.MyTeams,
                    DisplayOrder = user.Profile!.ContactFields.Count,
                    CreatedAt = now,
                    UpdatedAt = now
                }
            ], [], [], ct);

        // Never the handle itself: the audit log outlives erasure.
        await auditLog.LogAsync(
            KiezBurnAuditActions.DiscordPrefilled, AuditSubjectTypes.User, user.Id,
            "Discord handle added to the profile", nameof(DiscordPrefillJob));
        await refresher.RefreshAsync(user.Id, CancellationToken.None);
    }
}
