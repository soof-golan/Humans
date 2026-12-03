using AwesomeAssertions;
using Humans.AuditLog.Contracts;
using Humans.Base.Interfaces;
using Humans.Users.Contracts;
using Humans.Users.Data;
using Humans.Users.Data.Repositories;
using Humans.Users.Jobs;
using Humans.Users.Services;
using Humans.Users.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NodaTime;
using NodaTime.Testing;
using Xunit;

namespace Humans.Users.Tests.Services;

public sealed class DiscordPrefillServiceTests : IDisposable
{
    private readonly UsersDbContext _db;
    private readonly FakeClock _clock = new(Instant.FromUtc(2026, 12, 4, 12, 0));
    private readonly FakeUserDirectory _users = new();
    private readonly Handles _handles = new();
    private readonly Audit _audit = new();
    private readonly Refresher _refresher = new();
    private readonly DiscordPrefillService _service;

    public DiscordPrefillServiceTests()
    {
        var options = new DbContextOptionsBuilder<UsersDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        _db = new UsersDbContext(options);
        _service = new DiscordPrefillService(
            _users, new UserRepository(new TestDbContextFactory(options), _clock), _refresher, _handles, _audit, _audit, _clock);
    }

    public void Dispose() => _db.Dispose();

    private static CancellationToken Ct => Xunit.TestContext.Current.CancellationToken;

    [HumansFact]
    public async Task Prefill_LinkedMember_AddsHandleForTheirTeams()
    {
        var id = AddMember();

        await _service.PrefillAsync(Ct);

        var field = await _db.ContactFields.SingleAsync(Ct);
        field.UserId.Should().Be(id);
        field.FieldType.Should().Be(ContactFieldType.Discord);
        field.Value.Should().Be("spark");
        field.Visibility.Should().Be(ContactFieldVisibility.MyTeams);
        _refresher.Refreshed.Should().Equal(id);
        var entry = _audit.Entries.Should().ContainSingle().Subject;
        entry.Subject.Should().Be(id);
        entry.Description.Should().NotContain("spark");
    }

    [HumansFact]
    public async Task Prefill_HandleRemoved_NeitherAsksNorAdds()
    {
        AddMember();
        await _service.PrefillAsync(Ct);
        _handles.Asked.Clear();

        // The directory still lists no Discord field, as after the member removes it.
        await _service.PrefillAsync(Ct);

        _handles.Asked.Should().BeEmpty();
        (await _db.ContactFields.CountAsync(Ct)).Should().Be(1);
    }

    [HumansFact]
    public async Task Prefill_MarkedUnderMergedId_Skips()
    {
        var mergedId = Guid.NewGuid();
        AddMember(shape: info => info with { MergedUserIds = [mergedId] });
        _audit.Entries.Add((KiezBurnAuditActions.DiscordPrefilled.Name, mergedId, ""));

        await _service.PrefillAsync(Ct);

        _handles.Asked.Should().BeEmpty();
    }

    [HumansFact]
    public async Task Prefill_ExcludedMembers_AsksNothing()
    {
        AddMember(new ContactField { Id = Guid.NewGuid(), FieldType = ContactFieldType.Discord, Value = "own" });
        AddMember(shape: info => info with { IsFake = true });
        AddMember(shape: info => info with { State = UserState.Suspended });
        AddMember(shape: info => info with { DeletionRequestedAt = _clock.GetCurrentInstant() });
        AddMember(shape: info => info with { Profile = null });

        await _service.PrefillAsync(Ct);

        _handles.Asked.Should().BeEmpty();
    }

    [HumansTheory]
    [InlineData("token", true)]
    [InlineData("", false)]
    public void Jobs_BotToken_SchedulesPrefill(string token, bool scheduled)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?>(StringComparer.Ordinal) { ["DiscordPrefill:BotToken"] = token }).Build();
        using var services = new ServiceCollection().AddSingleton<IConfiguration>(configuration).BuildServiceProvider();

        var job = ((ISectionJobs)new KiezBurnContributions()).Jobs(services).Single(j => j.JobType == typeof(DiscordPrefillJob));

        (job.Cron.Length > 0).Should().Be(scheduled);
    }

    private Guid AddMember(ContactField? field = null, Func<UserInfo, UserInfo>? shape = null)
    {
        var now = _clock.GetCurrentInstant();
        var user = new User { Id = Guid.NewGuid(), PreferredLanguage = "en", CreatedAt = now, State = UserState.Active };
        var info = UserInfoFactory.Create(
            user,
            [new UserEmail { Id = Guid.NewGuid(), UserId = user.Id, Email = "a@example.com", IsVerified = true }],
            [],
            new Profile { Id = Guid.NewGuid(), UserId = user.Id, CreatedAt = now, UpdatedAt = now },
            field is null ? [] : [field], [], []);
        _users.Add(shape is null ? info : shape(info));
        return user.Id;
    }

    private sealed class Handles : IDiscordHandles
    {
        public List<string> Asked { get; } = [];

        public Task<string?> FindAsync(IReadOnlyList<string> emails, CancellationToken ct = default)
        {
            Asked.AddRange(emails);
            return Task.FromResult<string?>("spark");
        }
    }

    private sealed class Audit : IAuditLogService, IAuditViewerService
    {
        public List<(string Action, Guid Subject, string Description)> Entries { get; } = [];

        public Task LogAsync(AuditActionDefinition action, string entityType, Guid entityId, string description,
            string jobName, Guid? relatedEntityId = null, string? relatedEntityType = null)
        {
            Entries.Add((action.Name, entityId, description));
            return Task.CompletedTask;
        }

        public Task LogAsync(AuditActionDefinition action, string entityType, Guid entityId, string description,
            Guid actorUserId, Guid? relatedEntityId = null, string? relatedEntityType = null) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<AuditEvent>> GetForUserAsync(Guid userId, int count, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<AuditEvent>> GetFilteredAsync(string? entityType, Guid? entityId, Guid? userId,
            IReadOnlyList<string>? actions, int limit, bool includeRelated = false, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<AuditEvent>>([.. Entries
                .Where(e => actions!.Contains(e.Action, StringComparer.Ordinal))
                .Select(e => new AuditEvent(Guid.NewGuid(), Instant.MinValue, KiezBurnAuditActions.DiscordPrefilled,
                    null, null, entityType!, e.Subject, null, null, null, null, null, null, null, e.Description))]);
    }

    private sealed class Refresher : IUserInfoSliceRefresher
    {
        public List<Guid> Refreshed { get; } = [];

        public Task RefreshAsync(Guid userId, CancellationToken ct = default, string memberName = "", string filePath = "")
        {
            Refreshed.Add(userId);
            return Task.CompletedTask;
        }

        public Task RefreshUserFieldsAsync(User user, CancellationToken ct = default, string memberName = "", string filePath = "") =>
            throw new NotSupportedException();

        public Task RemoveAsync(Guid userId, CancellationToken ct = default, string memberName = "", string filePath = "") =>
            throw new NotSupportedException();

        public Task RefreshUserEmailsAsync(Guid userId, CancellationToken ct = default, string memberName = "", string filePath = "") =>
            throw new NotSupportedException();

        public Task RefreshExternalLoginsAsync(Guid userId, CancellationToken ct = default, string memberName = "", string filePath = "") =>
            throw new NotSupportedException();
    }
}
