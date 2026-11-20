using Humans.Base.Interfaces;
using Humans.Settings.Contracts;
using Microsoft.Extensions.DependencyInjection;

namespace Humans.Settings.Services;

/// <summary>
/// What every page asks of the active event, held in memory from one read: its switched-off sections and its name.
/// Flushed by every event-settings write, which covers both an edited row and a different event becoming active.
/// </summary>
internal sealed class SectionSwitches(
    IServiceScopeFactory scopeFactory,
    ExternalLinks externalLinks,
    IEnumerable<IReplacedByExternalMap> replacedByExternalMap,
    ILogger<SectionSwitches> logger)
    : ISectionSwitches, IEventSettingsChangeListener
{
    private readonly string[] _replacedByExternalMap =
        [.. replacedByExternalMap.Select(section => SectionSwitchboard.SectionNameOf(section.GetType()))];

    // Keyed on the event's own set, so the union is built once per cached read, not per request.
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<IReadOnlySet<string>, IReadOnlySet<string>>
        _withMapReplaced = [];

    private static readonly IReadOnlySet<string> None = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    private static readonly ActiveEvent NoEvent = new(None, null);

    private readonly Lock _gate = new();
    private ActiveEvent? _active;
    private int _version;

    private sealed record ActiveEvent(IReadOnlySet<string> SwitchedOff, string? Name);

    public async ValueTask<IReadOnlySet<string>> GetSwitchedOffAsync(CancellationToken cancellationToken = default)
    {
        var switchedOff = (await GetAsync(cancellationToken)).SwitchedOff;

        // An external map replaces the built-in one: read live, so saving or clearing the address needs no flush.
        if (externalLinks.MapEmbedUrl is null || _replacedByExternalMap.Length == 0)
            return switchedOff;

        return _withMapReplaced.GetValue(switchedOff, own =>
            own.Concat(_replacedByExternalMap).ToHashSet(StringComparer.OrdinalIgnoreCase));
    }

    /// <summary>Null with no active event, and when the read failed.</summary>
    public async ValueTask<string?> GetActiveEventNameAsync(CancellationToken cancellationToken = default) =>
        (await GetAsync(cancellationToken)).Name;

    private async ValueTask<ActiveEvent> GetAsync(CancellationToken cancellationToken)
    {
        int version;
        lock (_gate)
        {
            if (_active is { } cached)
                return cached;

            version = _version;
        }

        EventSettingsInfo? active;
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            active = await scope.ServiceProvider.GetRequiredService<ISettingsService>()
                .GetActiveEventSettingsAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Every page asks, including sign-in and the error pages, which must keep rendering with the database
            // down. Nothing is cached, so the next request asks again.
            logger.LogWarning(ex, "Could not read the active event; treating every section as on and the event as unnamed");
            return NoEvent;
        }

        var loaded = active is null
            ? NoEvent
            : new ActiveEvent(
                active.SwitchedOffSections is { Count: > 0 } names
                    ? names.ToHashSet(StringComparer.OrdinalIgnoreCase)
                    : None,
                active.EventName);

        lock (_gate)
        {
            // A write that landed while this read was in flight wins: leave the cache empty for the next caller.
            if (version == _version)
                _active = loaded;
        }

        return loaded;
    }

    public void EventSettingsChanged(Guid eventSettingsId)
    {
        lock (_gate)
        {
            _active = null;
            _version++;
        }
    }
}
