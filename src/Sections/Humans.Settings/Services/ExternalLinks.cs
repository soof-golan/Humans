using System.Collections.Concurrent;
using Humans.Settings.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Humans.Settings.Services;

/// <summary>
/// The deployment's admin-set addresses (wiki, embedded map), held in memory because the top nav and the response
/// headers ask on every request and a nav item's visibility check is synchronous. Read once at startup;
/// <see cref="Set"/> is called by the one write path.
/// </summary>
internal sealed class ExternalLinks(IServiceScopeFactory scopeFactory, ILogger<ExternalLinks> logger)
    : IHostedService, IPrivacyPolicyLink
{
    private static readonly string[] Keys =
        [SettingKeys.WikiUrl, SettingKeys.MapEmbedUrl, SettingKeys.MapSignInUrl, SettingKeys.PrivacyPolicyUrl];

    string? IPrivacyPolicyLink.Url => Get(SettingKeys.PrivacyPolicyUrl);

    /// <summary>Null when the embedded map has no sign-in step.</summary>
    public string? MapSignInUrl => Get(SettingKeys.MapSignInUrl);

    private readonly ConcurrentDictionary<string, string> _urls = new(StringComparer.Ordinal);

    /// <summary>Null when no wiki is set, which hides the nav entry.</summary>
    public string? WikiUrl => Get(SettingKeys.WikiUrl);

    /// <summary>Null when no map is set, which hides the nav entry and the page.</summary>
    public string? MapEmbedUrl => Get(SettingKeys.MapEmbedUrl);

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
