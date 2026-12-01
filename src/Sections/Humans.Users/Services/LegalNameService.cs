using Humans.AuditLog.Contracts;
using Humans.Auth.Contracts;
using Humans.Base.Interfaces;
using Humans.Users.Contracts;

namespace Humans.Users.Services;

/// <summary>
/// Kiez Burn fork: who sees a member's legal name. The member and the Board see it outright
/// (<see cref="CanViewDirectlyAsync"/>); any other Users reader gets it only through <see cref="RevealAsync"/>,
/// which records who looked against the member.
/// </summary>
internal sealed class LegalNameService(IUserService userService, IAuditLogService auditLogService) : IApplicationService
{
    /// <summary>The member or a Board member; static so the public profile card can ask without the service.</summary>
    /// <param name="users">Resolves the viewer.</param>
    /// <param name="roles">Answers the Board question.</param>
    /// <param name="subjectUserId">The member's live id.</param>
    /// <param name="viewerUserId">The signed-in id; a merged-away one resolves to the survivor.</param>
    /// <param name="ct">Cancels the lookups.</param>
    public static async Task<bool> CanViewDirectlyAsync(IUserService users, ISystemRoleService roles,
        Guid subjectUserId, Guid? viewerUserId, CancellationToken ct = default)
    {
        if (viewerUserId is not { } id || await users.GetUserInfoAsync(id, ct) is not { } viewer)
            return false;

        return viewer.Id == subjectUserId || await roles.IsUserBoardMemberAsync(viewer.Id, ct);
    }

    /// <summary>Null when the member is unknown or has no legal name on file; then nothing is audited.</summary>
    public async Task<string?> RevealAsync(Guid subjectUserId, Guid actorUserId, CancellationToken ct = default)
    {
        // A merged-away id resolves to the survivor, whose id is what the member's own page lists.
        var subject = await userService.GetUserInfoAsync(subjectUserId, ct);
        if (subject is null || subject.FullName.Length == 0) return null;

        await auditLogService.LogAsync(
            KiezBurnAuditActions.LegalNameRevealed, AuditSubjectTypes.User, subject.Id,
            $"Legal name revealed for user {subject.Id}", actorUserId);
        return subject.FullName;
    }
}
