using System.Reflection;
using Humans.Base.Attributes;
using Microsoft.AspNetCore.Http;

namespace Humans.Base.Interfaces;

/// <summary>
/// The sections an admin switched off for the active event. Softer than <see cref="ISection.IsActive"/>: a
/// switched-off section stays composed (services and data stay, so the sections that consume it keep working), but
/// its pages answer 404, nothing it contributes to nav, dashboards or admin renders, and its recurring jobs skip
/// their runs unless marked <see cref="Humans.Base.Attributes.StaysOnWhenSectionIsOffAttribute"/>.
/// </summary>
/// <remarks>Settings owns the list, because it owns the event row the list is stored on.</remarks>
public interface ISectionSwitches
{
    /// <summary>
    /// Section names as <see cref="ISectionCatalog"/> spells them, and section parts as
    /// <c>&lt;Section&gt;/&lt;Part&gt;</c> (<see cref="SectionPartAttribute"/>). Empty with no active event.
    /// </summary>
    ValueTask<IReadOnlySet<string>> GetSwitchedOffAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// Carries one request's switched-off set from the MVC filter that loads it to the view components that compose
/// section contributions, so they filter synchronously and all see the same answer.
/// </summary>
public static class SectionSwitchboard
{
    private static readonly object ItemsKey = new();

    private static readonly IReadOnlySet<string> None = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    public static void SetSwitchedOffSections(this HttpContext httpContext, IReadOnlySet<string> switchedOff) =>
        httpContext.Items[ItemsKey] = switchedOff;

    /// <summary>Empty when nothing loaded a set for this request: an unfiltered page, never a broken one.</summary>
    public static IReadOnlySet<string> SwitchedOffSections(this HttpContext? httpContext) =>
        httpContext?.Items[ItemsKey] as IReadOnlySet<string> ?? None;

    /// <summary>Drops the contributions of sections switched off for this request.</summary>
    public static IEnumerable<T> SwitchedOn<T>(this IEnumerable<T> contributions, HttpContext? httpContext)
        where T : class
    {
        var switchedOff = httpContext.SwitchedOffSections();
        return switchedOff.Count == 0
            ? contributions
            : contributions.Where(c => !switchedOff.IsSwitchedOff(SwitchNameOf(c.GetType())));
    }

    /// <summary>Separates a section from its part in a switch name: <c>Events/Submissions</c>.</summary>
    public const char PartSeparator = '/';

    /// <summary>
    /// Joins the switches that each turn one thing off (<see cref="SwitchedOffWithAttribute"/>): <c>Teams+Google</c>.
    /// </summary>
    public const char WithSeparator = '+';

    /// <summary>
    /// The switch that turns a type, or one of its actions, off: its section's name (<see cref="SectionNameOf"/>), or
    /// <c>&lt;Section&gt;/&lt;Part&gt;</c> when the action or the type is in a <see cref="SectionPartAttribute"/> part,
    /// followed by <c>+&lt;Section&gt;</c> when it is also <see cref="SwitchedOffWithAttribute"/> another section. A
    /// name no switch has when the type or the action is <see cref="StaysOnWhenSectionIsOffAttribute"/>.
    /// </summary>
    public static string SwitchNameOf(Type type, MethodInfo? action = null)
    {
        var section = SectionNameOf(type);
        if (type.IsDefined(typeof(StaysOnWhenSectionIsOffAttribute), inherit: false))
            return section;
        if (action?.IsDefined(typeof(StaysOnWhenSectionIsOffAttribute), inherit: false) == true)
            return $"{type.FullName ?? type.Name}.{action.Name}";

        var part = action?.GetCustomAttribute<SectionPartAttribute>(inherit: false)
                   ?? type.GetCustomAttribute<SectionPartAttribute>(inherit: false);
        var own = part is null ? section : $"{section}{PartSeparator}{part.Name}";

        var with = action?.GetCustomAttribute<SwitchedOffWithAttribute>(inherit: false)
                   ?? type.GetCustomAttribute<SwitchedOffWithAttribute>(inherit: false);
        return with is null ? own : $"{own}{WithSeparator}{SectionNameOf(with.Section)}";
    }

    /// <summary>
    /// Whether the section <paramref name="section"/> ships in is on for this request, for markup that belongs to
    /// another section's feature (Teams' column of Google Workspace accounts). True when nothing loaded a set.
    /// </summary>
    public static bool IsSwitchedOn(this HttpContext? httpContext, Type section) =>
        !httpContext.SwitchedOffSections().IsSwitchedOff(SwitchNameOf(section));

    /// <summary>
    /// Whether a switch name is off: switched off itself, a part of a switched-off section, or joined
    /// (<see cref="WithSeparator"/>) to a switch that is off.
    /// </summary>
    public static bool IsSwitchedOff(this IReadOnlySet<string> switchedOff, string? switchName)
    {
        if (switchName is null || switchedOff.Count == 0)
            return false;

        var with = switchName.IndexOf(WithSeparator, StringComparison.Ordinal);
        if (with > 0)
            return switchedOff.IsSwitchedOff(switchName[..with]) || switchedOff.IsSwitchedOff(switchName[(with + 1)..]);

        if (switchedOff.Contains(switchName))
            return true;

        var separator = switchName.IndexOf(PartSeparator, StringComparison.Ordinal);
        return separator > 0 && switchedOff.Contains(switchName[..separator]);
    }

    /// <summary>
    /// The section a type ships in, from its assembly name (<c>Humans.Cantina</c> is <c>Cantina</c>). A type outside
    /// any section (Shell, Base) yields a name no section has, so it is never switched off; so does one marked
    /// <see cref="StaysOnWhenSectionIsOffAttribute"/>.
    /// </summary>
    public static string SectionNameOf(Type type)
    {
        if (type.IsDefined(typeof(StaysOnWhenSectionIsOffAttribute), inherit: false))
            return type.FullName ?? type.Name;

        var assemblyName = type.Assembly.GetName().Name ?? string.Empty;
        return assemblyName.StartsWith("Humans.", StringComparison.Ordinal)
            ? assemblyName["Humans.".Length..]
            : assemblyName;
    }
}
