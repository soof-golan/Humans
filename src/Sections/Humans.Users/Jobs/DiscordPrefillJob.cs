using Hangfire;
using Humans.Base.Interfaces;
using Humans.Users.Services;

namespace Humans.Users.Jobs;

[DisableConcurrentExecution(timeoutInSeconds: 300)]
internal sealed class DiscordPrefillJob(DiscordPrefillService prefill) : IRecurringJob
{
    // A failure, Discord's rate limit included, is left to Hangfire's retry: members already filled are skipped.
    public Task ExecuteAsync(CancellationToken cancellationToken = default) => prefill.PrefillAsync(cancellationToken);
}
