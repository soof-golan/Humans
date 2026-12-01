namespace Humans.Base.Attributes;

/// <summary>
/// Marks a controller, or one action, that keeps answering, and keeps its links, while an admin has switched its
/// section off for the event (<c>ISectionSwitches</c>). For the rare page a member is owed whatever the organisation
/// chooses to run: their own personal-data export and deletion; and who sits on the Board, which an association has
/// whether or not it runs Governance's applications and votes.
/// </summary>
/// <remarks>
/// On a recurring job, it keeps the job running while its section is off: data retention, and work other sections
/// lean on (the email outbox, the legal documents admission needs).
/// </remarks>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, Inherited = false, AllowMultiple = false)]
public sealed class StaysOnWhenSectionIsOffAttribute : Attribute;
