using Humans.Settings.Contracts;

namespace Humans.Settings.Services;

internal sealed record EventSettingsSaveResult(bool Succeeded, string? ErrorMessage = null);

/// <summary>Adds the event-settings write, which is off the cross-section contract.</summary>
internal interface ISettingsWriteService : ISettingsService
{
    /// <summary>Every key/value row, for the cache's snapshot.</summary>
    Task<IReadOnlyDictionary<string, string>> GetAllValuesAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Upserts by <see cref="EventSettingsInfo.Id"/> (blank mints a new cycle) and audits every call, even an unchanged
    /// save, naming <paramref name="actorUserId"/>. The posted timezone is ignored: the row stores the global one.
    /// </summary>
    /// <returns>An expected refusal when dates are invalid, another row is already active, or a map address is not an
    /// absolute https address.</returns>
    Task<EventSettingsSaveResult> SaveEventSettingsAsync(
        EventSettingsInfo settings, Guid actorUserId, CancellationToken cancellationToken = default);

    /// <summary>Sets the global timezone and audits it, naming <paramref name="actorUserId"/>.</summary>
    /// <returns>An expected refusal when <paramref name="timeZoneId"/> is not an IANA id.</returns>
    Task<EventSettingsSaveResult> SaveTimeZoneAsync(
        string timeZoneId, Guid actorUserId, CancellationToken cancellationToken = default);

    /// <summary>Sets the app-wide retention period and audits it, naming <paramref name="actorUserId"/>.</summary>
    /// <returns>An expected refusal when <paramref name="days"/> is below 1.</returns>
    Task<EventSettingsSaveResult> SaveRetentionDaysAsync(
        int days, Guid actorUserId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Sets the wiki address the top nav links to and audits it, naming <paramref name="actorUserId"/>. Blank clears
    /// it, which hides the nav entry.
    /// </summary>
    /// <returns>An expected refusal when <paramref name="url"/> is not an absolute https address.</returns>
    Task<EventSettingsSaveResult> SaveWikiUrlAsync(
        string? url, Guid actorUserId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Sets the address of the organisation's own privacy policy, which the built-in policy page then redirects to;
    /// audited, naming <paramref name="actorUserId"/>. Blank clears it, which shows the built-in page again.
    /// </summary>
    /// <returns>An expected refusal when <paramref name="url"/> is not an absolute https address.</returns>
    Task<EventSettingsSaveResult> SavePrivacyPolicyUrlAsync(
        string? url, Guid actorUserId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Makes <paramref name="eventSettingsId"/> the active event and the previously active one Inactive, in one
    /// audited step naming <paramref name="actorUserId"/>.
    /// </summary>
    /// <returns>An expected refusal when the row is unknown or Deleted.</returns>
    Task<EventSettingsSaveResult> ActivateEventSettingsAsync(
        Guid eventSettingsId, Guid actorUserId, CancellationToken cancellationToken = default);
}
