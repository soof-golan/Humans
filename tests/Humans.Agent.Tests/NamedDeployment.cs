using Humans.Base.Interfaces;
using Humans.Settings.Contracts;
using NodaTime;
using System.Globalization;

namespace Humans.Agent.Tests;

/// <summary>
/// A deployment that names its organisation, as <c>Terminology/kiezburn.json</c> does: only English text is
/// renamed, so a caller running in another culture sees the stock names.
/// </summary>
internal sealed class RenamingTerminology : ITerminology
{
    public string Apply(string text) =>
        string.Equals(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName, "en", StringComparison.Ordinal)
            ? text.Replace("Nobodies Collective", "Kiez Burn e.V.", StringComparison.Ordinal)
                .Replace("Elsewhere", "Kiez Burn", StringComparison.Ordinal)
            : text;
}

/// <summary>Event settings holding one active event, or none.</summary>
internal sealed class ActiveEventSettings(string? eventName) : ISettingsService
{
    public EventSettingsInfo? GetActiveEventSettings() => eventName is null
        ? null
        : new EventSettingsInfo(
            Guid.NewGuid(), eventName, 2027, "Europe/Berlin", new LocalDate(2027, 7, 1), -7, 4, 6,
            new Dictionary<int, int>(), null, null);

    public Task<string?> GetValueAsync(string key, CancellationToken cancellationToken = default) =>
        Task.FromResult<string?>(null);

    public Task SetValueAsync(string key, string value, CancellationToken cancellationToken = default) =>
        Task.CompletedTask;

    public Task<string> GetTimeZoneIdAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult("Europe/Berlin");

    public Task<EventSettingsInfo?> GetEventSettingsByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult<EventSettingsInfo?>(null);

    public Task<IReadOnlyList<EventSettingsInfo>> GetAllEventSettingsAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<EventSettingsInfo>>([]);
}
