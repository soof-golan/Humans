namespace Humans.Events;

/// <summary>
/// Kiez Burn fork: the parts of Events an admin can switch off on their own for the event
/// (<see cref="Humans.Base.Attributes.SectionPartAttribute"/>).
/// </summary>
internal static class EventsParts
{
    /// <summary>
    /// Everything but the programme: submitting, editing and withdrawing entries, My Submissions, moderation, the
    /// dashboard, categories and venues, export and the guide settings. Off, members can still browse the approved
    /// programme, keep a schedule of favourites, and read the public API.
    /// </summary>
    public const string Submissions = "Submissions";
}
