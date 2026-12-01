using NodaTime;

namespace Humans.Settings.Contracts;

/// <summary>
/// The calendar shape, implemented by both the Settings entity and <see cref="EventSettingsInfo"/>, so calendar
/// helpers accept either without the entity leaving the section. Members use BCL and NodaTime types only.
/// </summary>
public interface IEventSettingsInfo
{
    /// <summary>IANA timezone ID.</summary>
    string TimeZoneId { get; }

    /// <summary><see cref="TimeZoneId"/> resolved; UTC when the id is unknown.</summary>
    /// <remarks><c>sealed</c> so every implementer resolves the zone the same way.</remarks>
    public sealed DateTimeZone TimeZone => DateTimeZoneProviders.Tzdb.GetZoneOrNull(TimeZoneId) ?? DateTimeZone.Utc;

    /// <summary>The date gates open — DayOffset 0.</summary>
    LocalDate GateOpeningDate { get; }

    /// <summary>
    /// Offset for the last event day (inclusive). Strike starts at EventEndOffset + 1, or on that day at
    /// <see cref="StrikeStartTime"/> when one is set.
    /// </summary>
    int EventEndOffset { get; }

    /// <summary>
    /// The time on the last event day from which strike begins (a burn that strikes from Sunday noon). Null: strike
    /// begins the day after.
    /// </summary>
    LocalTime? StrikeStartTime { get; }

    /// <summary>The first day a strike shift can fall on.</summary>
    /// <remarks><c>sealed</c> so every implementer draws the boundary the same way.</remarks>
    public sealed int FirstStrikeDayOffset => StrikeStartTime is null ? EventEndOffset + 1 : EventEndOffset;

    /// <summary>After this instant, non-privileged users cannot sign up for or bail build shifts.</summary>
    Instant? EarlyEntryClose { get; }

    /// <summary>
    /// True once <paramref name="now"/> ≥ <see cref="EarlyEntryClose"/>. Callers AND this with the viewer's privilege
    /// and <c>Shift.IsEarlyEntry</c>.
    /// </summary>
    /// <remarks>
    /// <c>sealed</c> so implementers cannot override the clock rule, and so <c>EventSettingsInfo</c>'s same-named method
    /// can forward here without dispatching back into itself.
    /// </remarks>
    public sealed bool IsEarlyEntryClosed(Instant now) =>
        EarlyEntryClose.HasValue && now >= EarlyEntryClose.Value;

    /// <summary>
    /// Page-level eligibility: the close has passed and the viewer is not privileged. Per-team server gates compose
    /// <see cref="IsEarlyEntryClosed"/> with privilege directly instead.
    /// </summary>
    /// <remarks><c>sealed</c> for the same reason as <see cref="IsEarlyEntryClosed"/>.</remarks>
    public sealed bool IsEarlyEntrySignupsClosedFor(bool isPrivileged, Instant now) =>
        !isPrivileged && IsEarlyEntryClosed(now);
}
