namespace Humans.Base.Attributes;

/// <summary>
/// Switches a controller, one action, or a view component off with another section as well as its own
/// (<c>ISectionSwitches</c>): the section <paramref name="section"/> ships in, named by any of its types so nobody
/// spells it. For another section's feature hosted here — Teams provisioning a Google Workspace account — which should
/// answer 404 and lose its links while that section is off. On an action it overrides its controller's.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, Inherited = false, AllowMultiple = false)]
public sealed class SwitchedOffWithAttribute(Type section) : Attribute
{
    public Type Section { get; } = section;
}
