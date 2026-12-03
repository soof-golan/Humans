using Hangfire;
using Humans.Base.Interfaces;
using Humans.Users.Services;

namespace Humans.Users.Jobs;

/// <summary>The schedule, metric and failure boundary; the work is <see cref="DiscordPrefillService"/>.</summary>
[DisableConcurrentExecution(timeoutInSeconds: 300)]
internal sealed class DiscordPrefillJob(
    DiscordPrefillService prefill,
    IHumansMetrics metrics,
    ILogger<DiscordPrefillJob> logger) : IRecurringJob
{
    public async Task ExecuteAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var filled = await prefill.PrefillAsync(cancellationToken);
            metrics.RecordJobRun("discord_prefill", "success");
            logger.LogInformation("Discord prefill added {Count} handles", filled);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            logger.LogWarning("Discord prefill interrupted by shutdown");
            throw;
        }
        catch (Exception ex)
        {
            metrics.RecordJobRun("discord_prefill", "failure");
            logger.LogError(ex, "Error prefilling Discord handles");
            throw;
        }
    }
}
