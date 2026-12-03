using System.Net;
using System.Net.Http.Json;
using AwesomeAssertions;
using Humans.Integration.Tests.Infrastructure;
using Humans.Users.Services;
using Microsoft.Extensions.Configuration;
using Npgsql;
using Xunit;

namespace Humans.Integration.Tests.Services;

/// <summary>
/// The portal's <c>users</c> table as its migrations make it, read through a login that may select only the two
/// columns <c>fly.toml</c> asks for.
/// </summary>
public sealed class PortalDiscordHandlesTests(HumansTestDatabase database)
{
    [HumansFact]
    public async Task Find_LinkedAccounts_NamesThoseInTheServer()
    {
        var ct = TestContext.Current.CancellationToken;
        var name = $"portal_{Guid.NewGuid():N}";
        var admin = await database.CreateEmptyDatabaseAsync(name, ct);
        try
        {
            await using (var connection = new NpgsqlConnection(admin))
            {
                await connection.OpenAsync(ct);
                await using var setup = new NpgsqlCommand($"""
                    create table users(id serial primary key, email varchar unique not null, attrs jsonb);
                    alter table users add name text not null default '', add discord_id text not null default '', add admin bool not null default false;
                    insert into users(email, discord_id) values
                        ('linked@example.com', '100000000000000001'),
                        ('left@example.com', '100000000000000002'),
                        ('unlinked@example.com', ''),
                        ('mistyped@example.com', '../../users/1');
                    create role {name} login password 'reader';
                    grant select (email, discord_id) on users to {name};
                    """, connection);
                await setup.ExecuteNonQueryAsync(ct);
            }

            var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>(StringComparer.Ordinal)
            {
                ["DiscordPrefill:BotToken"] = "token",
                ["DiscordPrefill:GuildId"] = "9",
                ["DiscordPrefill:AccountsDatabase"] =
                    new NpgsqlConnectionStringBuilder(admin) { Username = name, Password = "reader" }.ConnectionString
            }).Build();
            var handles = new PortalDiscordHandles(new HttpClient(new Discord()), configuration);

            (await handles.FindAsync(["unlinked@example.com", "Linked@Example.com"], ct)).Should().Be("spark");
            (await handles.FindAsync(["left@example.com", "mistyped@example.com", "nobody@example.com"], ct)).Should().BeNull();
        }
        finally
        {
            await database.DropDatabaseAsync(name, CancellationToken.None);
        }
    }

    /// <summary>Knows one member; any other id, and any other path, is not found.</summary>
    private sealed class Discord : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            request.Headers.Authorization!.ToString().Should().Be("Bot token");
            request.RequestUri!.AbsolutePath.Should().StartWith("/api/v10/guilds/9/members/10000000000000000");
            return Task.FromResult(request.RequestUri.AbsolutePath.EndsWith('1')
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = JsonContent.Create(new { user = new { username = "spark" } }) }
                : new HttpResponseMessage(HttpStatusCode.NotFound));
        }
    }
}
