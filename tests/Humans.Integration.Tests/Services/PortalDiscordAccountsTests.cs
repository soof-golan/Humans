using AwesomeAssertions;
using Humans.Integration.Tests.Infrastructure;
using Humans.Users.Services;
using Microsoft.Extensions.Options;
using Npgsql;
using Xunit;

namespace Humans.Integration.Tests.Services;

/// <summary>
/// The portal's <c>users</c> table as its migrations make it, read through a login that may select only the two
/// columns <c>fly.toml</c> asks for.
/// </summary>
public sealed class PortalDiscordAccountsTests(HumansTestDatabase database)
{
    [HumansFact]
    public async Task FindIds_RestrictedLogin_ReturnsWellFormedLinks()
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
                        ('unlinked@example.com', ''),
                        ('mistyped@example.com', '../../users/1'),
                        ('other@example.com', '100000000000000002');
                    create role {name} login password 'reader';
                    grant select (email, discord_id) on users to {name};
                    """, connection);
                await setup.ExecuteNonQueryAsync(ct);
            }

            var reader = new NpgsqlConnectionStringBuilder(admin) { Username = name, Password = "reader" };
            var accounts = new PortalDiscordAccounts(Options.Create(new DiscordPrefillOptions
            {
                AccountsDatabase = reader.ConnectionString
            }));

            var ids = await accounts.FindIdsAsync(
                ["Linked@Example.com", "unlinked@example.com", "mistyped@example.com", "nobody@example.com"], ct);

            ids.Should().ContainSingle();
            ids["Linked@Example.com"].Should().Be("100000000000000001");
        }
        finally
        {
            await database.DropDatabaseAsync(name, CancellationToken.None);
        }
    }
}
