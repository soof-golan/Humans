using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

namespace Humans.Users.Services;

/// <summary>
/// An endpoint that knows which Discord account belongs to an email: POST <c>{ "email" }</c> with a bearer token,
/// answering <c>{ "username" }</c>, or 404 when nothing is linked. Off unless both are set.
/// </summary>
internal sealed class DiscordLookupOptions
{
    public const string SectionName = "DiscordLookup";
    public const string UrlKey = "DiscordLookup:Url";
    public const string TokenKey = "DiscordLookup:Token";

    public string? Url { get; set; }

    public string? Token { get; set; }

    public static bool IsConfigured(IConfiguration configuration) =>
        !string.IsNullOrWhiteSpace(configuration[UrlKey]) && !string.IsNullOrWhiteSpace(configuration[TokenKey]);
}

internal sealed class DiscordLookupClient(HttpClient http, IOptions<DiscordLookupOptions> options)
{
    /// <summary>Null when no Discord account is linked to the email. Any other failure throws.</summary>
    public async Task<string?> FindUsernameAsync(string email, CancellationToken ct = default)
    {
        // The email goes in the body, so it stays out of access logs.
        using var request = new HttpRequestMessage(HttpMethod.Post, options.Value.Url)
        {
            Content = JsonContent.Create(new { email })
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", options.Value.Token);

        using var response = await http.SendAsync(request, ct);
        if (response.StatusCode == HttpStatusCode.NotFound)
            return null;

        response.EnsureSuccessStatusCode();
        var username = (await response.Content.ReadFromJsonAsync<Answer>(ct))?.Username?.Trim();
        return string.IsNullOrEmpty(username) ? null : username;
    }

    private sealed record Answer(string? Username);
}
