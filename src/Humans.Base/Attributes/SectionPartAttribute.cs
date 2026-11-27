namespace Humans.Base.Attributes;

/// <summary>
/// Puts a controller, one action, or a view component in a named part of its section that an admin can switch off
/// on its own for the event (<c>ISectionSwitches</c>), as <c>&lt;Section&gt;/&lt;Part&gt;</c>: the part answers 404 and
/// loses its links while the rest of the section keeps answering. Switching the whole section off takes its parts
/// with it. On an action it overrides its controller's part.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, Inherited = false, AllowMultiple = false)]
public sealed class SectionPartAttribute(string name) : Attribute
{
    public string Name { get; } = name;
}
