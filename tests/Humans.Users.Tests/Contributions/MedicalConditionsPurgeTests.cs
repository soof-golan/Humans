using AwesomeAssertions;
using Humans.AuditLog.Contracts;
using Humans.Base.Interfaces;
using Humans.Users.Contracts;
using Humans.Users.Data;
using Humans.Users.Data.Repositories;
using Humans.Users.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NodaTime;
using NodaTime.Testing;

namespace Humans.Users.Tests.Contributions;

/// <summary>
/// Kiez Burn collects no health data: the purge migration lists who still has some without showing it, clears it, and
/// audits each clear against the acting admin.
/// </summary>
public sealed class MedicalConditionsPurgeTests : IDisposable
{
    private sealed class RecordingAudit : IAuditLogService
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

    private readonly UsersDbContext _db;
    private readonly FakeClock _clock = new(Instant.FromUtc(2026, 12, 1, 12, 0));
    private readonly RecordingAudit _audit = new();
    private readonly IServiceProvider _services;
    private readonly Guid _actorId = Guid.NewGuid();

    public MedicalConditionsPurgeTests()
    {
        var options = new DbContextOptionsBuilder<UsersDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        _db = new UsersDbContext(options);
        _services = new ServiceCollection()
            .AddSingleton<IUserRepository>(new UserRepository(new TestDbContextFactory(options), _clock))
            .AddSingleton<IAuditLogService>(_audit)
            .AddSingleton<MedicalConditionsPurge>()
            .BuildServiceProvider();
    }

    public void Dispose() => _db.Dispose();

    private static CancellationToken Ct => Xunit.TestContext.Current.CancellationToken;

    private static DataMigration Migration() =>
        ((ISectionDataMigrations)new KiezBurnContributions()).Migrations()
            .Single(m => string.Equals(m.Key, KiezBurnContributions.PurgeMedicalConditionsKey, StringComparison.Ordinal));

    private async Task<Guid> SeedAsync(string? medical)
    {
        var now = _clock.GetCurrentInstant();
        var user = new User
        {
            Id = Guid.NewGuid(),
            UserName = $"user-{Guid.NewGuid():N}@example.com",
            Email = $"user-{Guid.NewGuid():N}@example.com",
            CreatedAt = now,
        };
        _db.Users.Add(user);
        _db.Profiles.Add(new Profile { Id = Guid.NewGuid(), UserId = user.Id, CreatedAt = now, UpdatedAt = now, MedicalConditions = medical });
        await _db.SaveChangesAsync(Ct);
        _db.ChangeTracker.Clear();
        return user.Id;
    }

    [HumansFact]
    public async Task Status_ListsHolders_WithoutTheirText()
    {
        var holder = await SeedAsync("Epilepsy");
        await SeedAsync(null);
        await SeedAsync("  ");

        var status = await Migration().Status(_services, Ct);

        status.PendingRows.Should().ContainSingle()
            .Which.Should().Equal(holder.ToString(), "8 characters");
        status.PendingRows.SelectMany(r => r).Should().NotContain(c => c.Contains("Epilepsy", StringComparison.Ordinal));
    }

    [HumansFact]
    public async Task Apply_ClearsEveryHolder_AuditedAgainstTheActor()
    {
        var first = await SeedAsync("Epilepsy");
        var second = await SeedAsync("Asthma");
        var migration = Migration();

        (await migration.Apply(_services, _actorId, Ct)).Should().Be(2);

        (await _db.Profiles.AsNoTracking().Select(p => p.MedicalConditions).ToListAsync(Ct)).Should().OnlyContain(m => m == null);
        _audit.Entries.Should().BeEquivalentTo(
        [
            (KiezBurnAuditActions.MedicalConditionsPurged.Name, first, $"Medical conditions purged for user {first}", _actorId),
            (KiezBurnAuditActions.MedicalConditionsPurged.Name, second, $"Medical conditions purged for user {second}", _actorId),
        ]);
        (await migration.Status(_services, Ct)).Done.Should().BeTrue();
        (await migration.Apply(_services, _actorId, Ct)).Should().Be(0);
    }
}
