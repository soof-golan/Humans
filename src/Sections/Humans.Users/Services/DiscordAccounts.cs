using Microsoft.Extensions.Options;
using Npgsql;

namespace Humans.Users.Services;

/// <summary>Which Discord account belongs to an email.</summary>
internal interface IDiscordAccounts
{
    /// <summary>Discord user ids by lowercase email; unlinked emails are absent.</summary>
    Task<IReadOnlyDictionary<string, string>> FindIdsAsync(IReadOnlyCollection<string> emails, CancellationToken ct = default);
}

/// <summary>
/// Kiez Burn fork: reads the portal's own database, not ours. Only <c>users.email</c> and <c>users.discord_id</c>; the
/// login needs no more than SELECT on those two columns.
/// </summary>
internal sealed class PortalDiscordAccounts(IOptions<DiscordPrefillOptions> options) : IDiscordAccounts
{
    // An admin can type anything into discord_id, and it ends up in a URL, so only a well-formed id counts.
    private const string Sql =
        "SELECT email, discord_id FROM users WHERE email = ANY($1) AND discord_id ~ '^[0-9]{17,20}$'";

    public async Task<IReadOnlyDictionary<string, string>> FindIdsAsync(
        IReadOnlyCollection<string> emails, CancellationToken ct = default)
    {
        // Unpooled: one query an hour should not hold a connection on someone else's database.
        var builder = new NpgsqlConnectionStringBuilder(options.Value.AccountsDatabase) { Pooling = false };
        await using var connection = new NpgsqlConnection(builder.ConnectionString);
        await connection.OpenAsync(ct);

        await using var command = new NpgsqlCommand(Sql, connection);
#pragma warning disable CA1308 // the portal stores emails lowercase
        command.Parameters.Add(new() { Value = emails.Select(e => e.ToLowerInvariant()).ToArray() });
#pragma warning restore CA1308

        var ids = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
            ids[reader.GetString(0)] = reader.GetString(1);
        return ids;
    }
}
