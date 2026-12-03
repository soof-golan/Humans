using Humans.AuditLog.Contracts;
using Humans.Auth.Contracts;
using Humans.Users.Contracts;
using NodaTime;

namespace Humans.Users.Tests.Infrastructure;

/// <summary>Members by id; an extra id may point at a survivor, as a merged-away account does.</summary>
internal sealed class FakeUserDirectory : IUserService
{
    private readonly Dictionary<Guid, UserInfo> _byId = [];

    public Guid Add(string firstName = "", string lastName = "")
    {
        var id = Guid.NewGuid();
        _byId[id] = UserInfoFixtures.FromUser(new User
        {
            Id = id, FirstName = firstName, LastName = lastName, PreferredLanguage = "en",
        });
        return id;
    }

    public void Add(UserInfo user) => _byId[user.Id] = user;

    public void Alias(Guid mergedId, Guid survivorId) => _byId[mergedId] = _byId[survivorId];

    public ValueTask<UserInfo?> GetUserInfoAsync(Guid userId, CancellationToken ct = default) =>
        ValueTask.FromResult(_byId.GetValueOrDefault(userId));

    public Task<IReadOnlyCollection<UserInfo>> GetAllUserInfosAsync(CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyCollection<UserInfo>>(_byId.Values);

    public ValueTask<IReadOnlyDictionary<Guid, UserInfo>> GetUserInfosAsync(IEnumerable<Guid> userIds, CancellationToken ct = default) =>
        throw new NotSupportedException();

    public Task<IReadOnlyList<HumanSearchResult>> SearchUsersAsync(string query, PersonSearchFields fields, int limit = 10, CancellationToken ct = default) =>
        throw new NotSupportedException();

    public ValueTask<UserInfo?> GetRawUserInfoAsync(Guid userId, CancellationToken ct = default) =>
        throw new NotSupportedException();

    public Task<IReadOnlyCollection<UserInfo>> GetAllRawUserInfosAsync(CancellationToken ct = default) =>
        throw new NotSupportedException();

    public Task<UserInfo?> GetByEmailOrAlternateAsync(string email, CancellationToken ct = default) =>
        throw new NotSupportedException();
}

/// <summary>Board membership from a set; every other role question is out of scope.</summary>
internal sealed class FakeBoardRoles : ISystemRoleService
{
    public HashSet<Guid> Board { get; } = [];

    public Task<bool> IsUserBoardMemberAsync(Guid userId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Board.Contains(userId));

    public Task<(IReadOnlyList<SystemRoleSummarySnapshot> Items, int TotalCount)> GetFilteredAsync(
        string? roleFilter, bool activeOnly, int page, int pageSize, Instant now, CancellationToken ct = default) =>
        throw new NotSupportedException();

    public Task<IReadOnlyList<SystemRoleSummarySnapshot>> GetByUserIdAsync(Guid userId, CancellationToken ct = default) =>
        throw new NotSupportedException();

    public Task<bool> IsUserAdminAsync(Guid userId, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<bool> IsUserTeamsAdminAsync(Guid userId, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<bool> HasActiveRoleAsync(Guid userId, string roleName, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<bool> HasAnyActiveAssignmentAsync(Guid userId, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<IReadOnlyList<Guid>> GetUserIdsWithActiveAssignmentsAsync(CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<IReadOnlyList<Guid>> GetActiveUserIdsInRoleAsync(string roleName, CancellationToken ct = default) =>
        throw new NotSupportedException();

    public Task<IReadOnlyList<SystemRoleSnapshot>> GetActiveForUserAsync(Guid userId, CancellationToken ct = default) =>
        throw new NotSupportedException();
}

/// <summary>Keeps every actor-attributed entry; job-attributed ones are out of scope.</summary>
internal sealed class RecordingAuditLog : IAuditLogService
{
    public List<(string Action, Guid Subject, string Description, Guid Actor)> Entries { get; } = [];

    public Task LogAsync(AuditActionDefinition action, string entityType, Guid entityId, string description,
        string jobName, Guid? relatedEntityId = null, string? relatedEntityType = null) =>
        throw new NotSupportedException();

    public Task LogAsync(AuditActionDefinition action, string entityType, Guid entityId, string description,
        Guid actorUserId, Guid? relatedEntityId = null, string? relatedEntityType = null)
    {
        Entries.Add((action.Name, entityId, description, actorUserId));
        return Task.CompletedTask;
    }
}
