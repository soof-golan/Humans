using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

namespace Humans.Users.Services;

/// <summary>The Discord prefill is off unless all three are set.</summary>
internal sealed class DiscordPrefillOptions
{
    public const string SectionName = "DiscordPrefill";
    public const string BotTokenKey = "DiscordPrefill:BotToken";
    public const string GuildIdKey = "DiscordPrefill:GuildId";
    public const string AccountsDatabaseKey = "DiscordPrefill:AccountsDatabase";

    public string? BotToken { get; set; }

    /// <summary>The Discord server (guild) the members are in; the bot must be in it too.</summary>
    public string? GuildId { get; set; }

    /// <summary>Connection string of the database that links emails to Discord accounts.</summary>
    public string? AccountsDatabase { get; set; }

    public static bool IsConfigured(IConfiguration configuration) =>
        new[] { BotTokenKey, GuildIdKey, AccountsDatabaseKey }.All(key => !string.IsNullOrWhiteSpace(configuration[key]));
}

internal sealed class DiscordClient(HttpClient http, IOptions<DiscordPrefillOptions> options)
{
    private const int UnknownMember = 10007;
    private const int UnknownUser = 10013;

    private static readonly TimeSpan LongestRateLimit = TimeSpan.FromSeconds(30);

    /// <summary>Null when the account is not in the server. Any other failure throws.</summary>
    public async Task<string?> FindUsernameAsync(string discordId, CancellationToken ct = default)
    {
        for (var attempt = 1; ; attempt++)
        {
            using var request = new HttpRequestMessage(
                HttpMethod.Get, $"https://discord.com/api/v10/guilds/{options.Value.GuildId}/members/{discordId}");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bot", options.Value.BotToken);
            request.Headers.UserAgent.ParseAdd("DiscordBot (https://github.com/nobodies-collective/Humans, 1.0)");

            using var response = await http.SendAsync(request, ct);
            if (response.StatusCode == HttpStatusCode.TooManyRequests && attempt < 3
                && response.Headers.RetryAfter?.Delta is { } wait && wait <= LongestRateLimit)
            {
                await Task.Delay(wait, ct);
                continue;
            }

            // Discord also answers 404 for a server the bot is not in, which is a setup mistake and must not pass
            // for "not linked".
            if (response.StatusCode == HttpStatusCode.NotFound
                && (await response.Content.ReadFromJsonAsync<Error>(ct))?.Code is UnknownMember or UnknownUser)
                return null;

            response.EnsureSuccessStatusCode();
            return (await response.Content.ReadFromJsonAsync<Member>(ct))?.User?.Username;
        }
    }

    private sealed record Member(DiscordUser? User);

    private sealed record DiscordUser(string? Username);

    private sealed record Error(int Code);
}
