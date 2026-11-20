namespace Humans.Settings.Contracts;

/// <summary>
/// The organisation's own privacy policy, when an admin has set its address. The Shell's built-in policy page
/// redirects there; held in memory, so that public page still needs no database.
/// </summary>
public interface IPrivacyPolicyLink
{
    /// <summary>Null while none is set, which shows the built-in page.</summary>
    string? Url { get; }
}
