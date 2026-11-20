using Humans.Settings.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Humans.Settings.Services;

/// <summary>
/// The deployment's wiki address, held in memory because the top nav asks on every page and a nav item's visibility
/// check is synchronous. Read once at startup; <see cref="Set"/> is called by the one write path.
/// </summary>
internal sealed class WikiLink(IServiceScopeFactory scopeFactory, ILogger<WikiLink> logger) : IHostedService
{
    private volatile string? _url;

    /// <summary>Null when no wiki is set, which hides the nav entry.</summary>
    public string? Url => _url;

    public void Set(string? url) => _url = string.IsNullOrWhiteSpace(url) ? null : url;

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            Set(await scope.ServiceProvider.GetRequiredService<ISettingsService>()
                .GetValueAsync(SettingKeys.WikiUrl, cancellationToken));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // A missing nav entry is not worth refusing to start over.
            logger.LogWarning(ex, "Could not read the wiki link; the nav entry stays hidden until it is saved again");
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
