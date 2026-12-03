using System.Net;
using System.Net.Http.Json;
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
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NodaTime;
using NodaTime.Testing;
using Xunit;

namespace Humans.Users.Tests.Services;

public sealed class DiscordPrefillServiceTests : IDisposable
{
    private const string Token = "bot-token";
    private const string GuildId = "930000000000000000";

    private readonly UsersDbContext _db;
    private readonly FakeClock _clock = new(Instant.FromUtc(2026, 12, 4, 12, 0));
    private readonly Directory _users = new();
    private readonly Portal _portal = new();
    private readonly Audit _audit = new();
    private readonly Refresher _refresher = new();
    private readonly DiscordPrefillService _service;

    public DiscordPrefillServiceTests()
    {
        var options = new DbContextOptionsBuilder<UsersDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options;
        _db = new UsersDbContext(options);
        _service = new DiscordPrefillService(
            _users,
            new UserRepository(new TestDbContextFactory(options), _clock),
            _refresher,
            _portal,
            new DiscordClient(new HttpClient(_portal), Options.Create(new DiscordPrefillOptions
            {
                BotToken = Token, GuildId = GuildId
            })),
            _audit, _audit, NullLogger<DiscordPrefillService>.Instance, _clock);
    }

    public void Dispose() => _db.Dispose();

    private static CancellationToken Ct => Xunit.TestContext.Current.CancellationToken;

    [HumansFact]
    public async Task Prefill_LinkedMember_AddsHandleForTheirTeams()
    {
        var id = AddMember("a@example.com");
        _portal.Link("a@example.com", Portal.Handle("spark"));

        var filled = await _service.PrefillAsync(Ct);

        filled.Should().Be(1);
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
        AddMember("a@example.com");
        _portal.Link("a@example.com", Portal.Handle("spark"));
        await _service.PrefillAsync(Ct);
        _portal.Asked.Clear();

        // The directory still lists no Discord field, as after the member removes it.
        (await _service.PrefillAsync(Ct)).Should().Be(0);

        _portal.Asked.Should().BeEmpty();
        (await _db.ContactFields.CountAsync(Ct)).Should().Be(1);
    }

    [HumansFact]
    public async Task Prefill_MarkedUnderMergedId_Skips()
    {
        var mergedId = Guid.NewGuid();
        AddMember("a@example.com", shape: info => info with { MergedUserIds = [mergedId] });
        _portal.Link("a@example.com", Portal.Handle("spark"));
        _audit.Entries.Add((KiezBurnAuditActions.DiscordPrefilled.Name, mergedId, ""));

        (await _service.PrefillAsync(Ct)).Should().Be(0);
    }

    [HumansFact]
    public async Task Prefill_ExcludedMembers_SendsNothing()
    {
        AddMember("has@example.com", new ContactField { Id = Guid.NewGuid(), FieldType = ContactFieldType.Discord, Value = "own" });
        AddMember("fake@example.com", shape: info => info with { IsFake = true });
        AddMember("suspended@example.com", shape: info => info with { State = UserState.Suspended });
        AddMember("leaving@example.com", shape: info => info with { DeletionRequestedAt = _clock.GetCurrentInstant() });
        AddMember("bare@example.com", shape: info => info with { Profile = null });

        await _service.PrefillAsync(Ct);

        _portal.Asked.Should().BeEmpty();
    }

    [HumansFact]
    public async Task Prefill_ExistingFields_AddsHandleLast()
    {
        AddMember("a@example.com", new ContactField
        {
            Id = Guid.NewGuid(), FieldType = ContactFieldType.Signal, Value = "x", DisplayOrder = 3
        });
        _portal.Link("a@example.com", Portal.Handle("spark"));

        await _service.PrefillAsync(Ct);

        (await _db.ContactFields.SingleAsync(Ct)).DisplayOrder.Should().Be(4);
    }

    [HumansFact]
    public async Task Prefill_ServerErrorForOneMember_FillsTheRest()
    {
        AddMember("broken@example.com");
        AddMember("a@example.com");
        _portal.Link("broken@example.com", Portal.Broken);
        _portal.Link("a@example.com", Portal.Handle("spark"));

        (await _service.PrefillAsync(Ct)).Should().Be(1);
    }

    [HumansFact]
    public async Task Prefill_RateLimited_Retries()
    {
        AddMember("a@example.com");
        _portal.Link("a@example.com", Portal.RateLimited, Portal.Handle("spark"));

        (await _service.PrefillAsync(Ct)).Should().Be(1);
    }

    [HumansFact]
    public async Task Prefill_AccountLeftServer_AddsNothing()
    {
        AddMember("a@example.com");
        _portal.Link("a@example.com", Portal.NotFound(code: 10007));

        (await _service.PrefillAsync(Ct)).Should().Be(0);

        _audit.Entries.Should().BeEmpty();
    }

    [HumansFact]
    public async Task Prefill_UnknownServer_Throws()
    {
        AddMember("a@example.com");
        _portal.Link("a@example.com", Portal.NotFound(code: 10004));

        var act = () => _service.PrefillAsync(Ct);

        await act.Should().ThrowAsync<HttpRequestException>();
    }

    [HumansFact]
    public async Task Prefill_TokenRefused_Throws()
    {
        AddMember("a@example.com");
        _portal.Link("a@example.com", Portal.Handle("spark"));
        _portal.AcceptedToken = "rotated";

        var act = () => _service.PrefillAsync(Ct);

        (await act.Should().ThrowAsync<HttpRequestException>()).Which.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [HumansTheory]
    [InlineData("t", "g", "Host=db", true)]
    [InlineData("", "g", "Host=db", false)]
    [InlineData("t", "", "Host=db", false)]
    [InlineData("t", "g", "", false)]
    public void Jobs_LookupConfigured_SchedulesPrefill(string token, string guild, string database, bool scheduled)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            ["DiscordPrefill:BotToken"] = token,
            ["DiscordPrefill:GuildId"] = guild,
            ["DiscordPrefill:AccountsDatabase"] = database
        }).Build();
        using var services = new ServiceCollection().AddSingleton<IConfiguration>(configuration).BuildServiceProvider();

        var job = ((ISectionJobs)new KiezBurnContributions()).Jobs(services).Single(j => j.JobType == typeof(DiscordPrefillJob));

        (job.Cron.Length > 0).Should().Be(scheduled);
    }

    private Guid AddMember(string email, ContactField? field = null, Func<UserInfo, UserInfo>? shape = null)
    {
        var now = _clock.GetCurrentInstant();
        var user = new User
        {
            Id = Guid.NewGuid(), BurnerName = "B", PreferredLanguage = "en", CreatedAt = now, State = UserState.Active
        };
        var info = UserInfoFactory.Create(
            user,
            [new UserEmail { Id = Guid.NewGuid(), UserId = user.Id, Email = email, IsVerified = true, IsPrimary = true }],
            [],
            new Profile { Id = Guid.NewGuid(), UserId = user.Id, CreatedAt = now, UpdatedAt = now },
            field is null ? [] : [field], [], []);
        _users.All.Add(shape is null ? info : shape(info));
        return user.Id;
    }

    /// <summary>The portal's email links, and Discord's answer for each linked account in turn.</summary>
    private sealed class Portal : HttpMessageHandler, IDiscordAccounts
    {
        private readonly Dictionary<string, (string Email, Queue<Func<HttpResponseMessage>> Answers)> _byId = new(StringComparer.Ordinal);

        public List<string> Asked { get; } = [];
        public string AcceptedToken { get; set; } = Token;

        public void Link(string email, params Func<HttpResponseMessage>[] answers) =>
            _byId[$"{100000000000000000 + _byId.Count}"] = (email, new(answers));

        public static Func<HttpResponseMessage> Handle(string username) => () =>
            new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(new { user = new { username } }) };

        public static Func<HttpResponseMessage> NotFound(int code) => () =>
            new HttpResponseMessage(HttpStatusCode.NotFound) { Content = JsonContent.Create(new { message = "Unknown", code }) };

        public static HttpResponseMessage RateLimited()
        {
            var response = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
            response.Headers.RetryAfter = new(TimeSpan.Zero);
            return response;
        }

        public static HttpResponseMessage Broken() => new(HttpStatusCode.BadGateway);

        public Task<IReadOnlyDictionary<string, string>> FindIdsAsync(IReadOnlyCollection<string> emails, CancellationToken ct = default)
        {
            Asked.AddRange(emails);
            return Task.FromResult<IReadOnlyDictionary<string, string>>(_byId
                .Where(p => emails.Contains(p.Value.Email, StringComparer.Ordinal))
                .ToDictionary(p => p.Value.Email, p => p.Key, StringComparer.Ordinal));
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (!string.Equals(request.Headers.Authorization?.ToString(), $"Bot {AcceptedToken}", StringComparison.Ordinal))
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Unauthorized));
            request.RequestUri!.AbsoluteUri.Should().StartWith($"https://discord.com/api/v10/guilds/{GuildId}/members/");
            return Task.FromResult(_byId[request.RequestUri.Segments[^1]].Answers.Dequeue()());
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
                .Where(e => e.Subject == entityId && actions!.Contains(e.Action, StringComparer.Ordinal))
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

    private sealed class Directory : IUserService
    {
        public List<UserInfo> All { get; } = [];

        public Task<IReadOnlyCollection<UserInfo>> GetAllUserInfosAsync(CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyCollection<UserInfo>>(All);

        public ValueTask<UserInfo?> GetUserInfoAsync(Guid userId, CancellationToken ct = default) =>
            throw new NotSupportedException();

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
}
