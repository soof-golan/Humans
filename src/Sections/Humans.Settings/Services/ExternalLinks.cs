using System.Collections.Concurrent;
using Humans.Settings.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Humans.Settings.Services;

/// <summary>
/// The deployment's admin-set addresses (wiki, privacy policy), held in memory because the top nav and the public
/// policy page ask on every request and a nav item's visibility check is synchronous. Read once at startup;
/// <see cref="Set"/> is called by the one write path.
/// </summary>
internal sealed class ExternalLinks(IServiceScopeFactory scopeFactory, ILogger<ExternalLinks> logger)
    : IHostedService, IPrivacyPolicyLink
{
    /// <summary>The app-wide map address from before it belonged to the event; read only as a fallback.</summary>
    internal const string LegacyMapEmbedUrlKey = "Links:MapEmbedUrl";

    /// <summary>The app-wide map sign-in address from before it belonged to the event; read only as a fallback.</summary>
    internal const string LegacyMapSignInUrlKey = "Links:MapSignInUrl";

    private static readonly string[] Keys =
        [SettingKeys.WikiUrl, SettingKeys.PrivacyPolicyUrl, LegacyMapEmbedUrlKey, LegacyMapSignInUrlKey];

    string? IPrivacyPolicyLink.Url => Get(SettingKeys.PrivacyPolicyUrl);

    private readonly ConcurrentDictionary<string, string> _urls = new(StringComparer.Ordinal);

    /// <summary>Null when no wiki is set, which hides the nav entry.</summary>
    public string? WikiUrl => Get(SettingKeys.WikiUrl);

    /// <summary>
    /// Stands in for an active event with no map of its own until the <c>settings.map-addresses-to-active-event</c>
    /// data migration moves it there and clears it.
    /// </summary>
    public string? LegacyMapEmbedUrl => Get(LegacyMapEmbedUrlKey);

    /// <inheritdoc cref="LegacyMapEmbedUrl" />
    public string? LegacyMapSignInUrl => Get(LegacyMapSignInUrlKey);

    public void Set(string key, string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
            _urls.TryRemove(key, out _);
        else
            _urls[key] = url;
    }

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var settings = scope.ServiceProvider.GetRequiredService<ISettingsService>();
            foreach (var key in Keys)
                Set(key, await settings.GetValueAsync(key, cancellationToken));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // A missing nav entry is not worth refusing to start over.
            logger.LogWarning(ex, "Could not read the external links; their nav entries stay hidden until they are saved again");
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    private string? Get(string key) => _urls.TryGetValue(key, out var url) ? url : null;
}
