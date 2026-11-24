namespace Humans.Base.Interfaces;

/// <summary>The external sites a section embeds in an iframe, which the Shell's response headers must allow.</summary>
public interface ISectionFrameSources : ISectionContribution
{
    /// <summary>
    /// Absolute https addresses, asked on every request. The Shell reduces each to its <c>https://host[:port]</c>
    /// origin and drops anything else, so an address needs no cleaning here.
    /// </summary>
    IEnumerable<string> FrameSources(IServiceProvider services);
}
