using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace Humans.Users.Services;

internal interface IDiscordHandles
{
    /// <summary>The username of the Discord account linked to one of the emails, if any.</summary>
    Task<string?> FindAsync(IReadOnlyList<string> emails, CancellationToken ct = default);
}

/// <summary>
/// Kiez Burn fork: the portal's own database (not ours) links emails to Discord ids; Discord names the accounts still in
/// the server.
/// </summary>
internal sealed class PortalDiscordHandles(HttpClient http, IConfiguration configuration) : IDiscordHandles
{
    public const string BotTokenKey = "DiscordPrefill:BotToken";
    public const string GuildIdKey = "DiscordPrefill:GuildId";
    public const string AccountsDatabaseKey = "DiscordPrefill:AccountsDatabase";

    // Portal admins type ids by hand and they end up in a URL, so only well-formed ones count.
    private const string Sql =
        "SELECT discord_id FROM users WHERE email IN (SELECT lower(e) FROM unnest($1) e) AND discord_id ~ '^[0-9]{17,20}$'";

    public async Task<string?> FindAsync(IReadOnlyList<string> emails, CancellationToken ct = default)
    {
        foreach (var id in await FindIdsAsync(emails, ct))
        {
            if (await FindUsernameAsync(id, ct) is { } username)
                return username;
        }
        return null;
    }

    private async Task<List<string>> FindIdsAsync(IReadOnlyList<string> emails, CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(configuration[AccountsDatabaseKey]);
        await connection.OpenAsync(ct);
        await using var command = new NpgsqlCommand(Sql, connection);
        command.Parameters.Add(new() { Value = emails.ToArray() });

        var ids = new List<string>();
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
            ids.Add(reader.GetString(0));
        return ids;
    }

    private async Task<string?> FindUsernameAsync(string discordId, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Get, $"https://discord.com/api/v10/guilds/{configuration[GuildIdKey]}/members/{discordId}");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bot", configuration[BotTokenKey]);
        // Discord refuses clients that name no bot.
        request.Headers.UserAgent.ParseAdd("DiscordBot (https://github.com/nobodies-collective/Humans, 1.0)");

        using var response = await http.SendAsync(request, ct);
        if (response.StatusCode == HttpStatusCode.NotFound)
            return null;
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<Member>(ct))?.User.Username;
    }

    private sealed record Member(DiscordUser User);

    private sealed record DiscordUser(string Username);
}
