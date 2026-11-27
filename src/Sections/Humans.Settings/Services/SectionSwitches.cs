using Humans.Base.Interfaces;
using Humans.Settings.Contracts;
using Microsoft.Extensions.DependencyInjection;

namespace Humans.Settings.Services;

/// <summary>
/// What every page asks of the active event, held in memory from one read: its switched-off sections, its name and
/// its map addresses. Flushed by every event-settings write, which covers both an edited row and a different event
/// becoming active. Synchronous underneath, because the nav and the response headers ask synchronously.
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

    private static readonly IReadOnlySet<string> None = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    private static readonly ActiveEvent NoEvent = new(None, null, null, null);

    private readonly Lock _gate = new();
    private ActiveEvent? _active;
    private int _version;

    private sealed record ActiveEvent(
        IReadOnlySet<string> SwitchedOff, string? Name, string? MapEmbedUrl, string? MapSignInUrl);

    public ValueTask<IReadOnlySet<string>> GetSwitchedOffAsync(CancellationToken cancellationToken = default) =>
        ValueTask.FromResult(Get().SwitchedOff);

    /// <summary>Null with no active event, and when the read failed.</summary>
    public ValueTask<string?> GetActiveEventNameAsync(CancellationToken cancellationToken = default) =>
        ValueTask.FromResult(Get().Name);

    /// <summary>The active event's embedded map; null with no active event, none set, or a failed read.</summary>
    public string? MapEmbedUrl => Get().MapEmbedUrl;

    /// <summary>The active event's map sign-in address; null when there is no sign-in step.</summary>
    public string? MapSignInUrl => Get().MapSignInUrl;

    private ActiveEvent Get()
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
            using var scope = scopeFactory.CreateScope();
            active = scope.ServiceProvider.GetRequiredService<ISettingsService>().GetActiveEventSettings();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Every page asks, including sign-in and the error pages, which must keep rendering with the database
            // down. Nothing is cached, so the next request asks again.
            logger.LogWarning(ex, "Could not read the active event; treating every section as on and the event as unnamed");
            return NoEvent;
        }

        var loaded = active is null ? NoEvent : Load(active);

        lock (_gate)
        {
            // A write that landed while this read was in flight wins: leave the cache empty for the next caller.
            if (version == _version)
                _active = loaded;
        }

        return loaded;
    }

    private ActiveEvent Load(EventSettingsInfo active)
    {
        var mapEmbedUrl = active.MapEmbedUrl ?? externalLinks.LegacyMapEmbedUrl;
        var switchedOff = (active.SwitchedOffSections ?? []).AsEnumerable();

        // An external map replaces the built-in one: an organisation gets one map, not two.
        if (mapEmbedUrl is not null)
            switchedOff = switchedOff.Concat(_replacedByExternalMap);

        var set = switchedOff.ToHashSet(StringComparer.OrdinalIgnoreCase);
        return new ActiveEvent(
            set.Count > 0 ? set : None,
            active.EventName,
            mapEmbedUrl,
            mapEmbedUrl is null ? null : active.MapSignInUrl ?? externalLinks.LegacyMapSignInUrl);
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
