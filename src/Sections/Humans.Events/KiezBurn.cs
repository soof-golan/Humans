namespace Humans.Events;

/// <summary>
/// Kiez Burn fork: the parts of Events an admin can switch off on their own for the event
/// (<see cref="Humans.Base.Attributes.SectionPartAttribute"/>).
/// </summary>
internal static class EventsParts
{
    /// <summary>
    /// What members do to put entries in: submitting, editing and withdrawing entries, My Submissions, and a camp's
    /// own submissions and bulk upload. Off, members can still browse the approved programme, keep a schedule of
    /// favourites, and read the public API, and the admins keep moderation, the dashboard, the import, categories
    /// and venues, export and the guide settings, which go only with Events itself.
    /// </summary>
    public const string Submissions = "Submissions";
}
