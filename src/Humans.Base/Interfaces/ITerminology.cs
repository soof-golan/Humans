namespace Humans.Base.Interfaces;

/// <summary>
/// The deployment's own words for the stock vocabulary (<c>Branding:Terminology</c>). Resx strings pass through it
/// without anyone asking; a section calls it only for display text that never was a resx string, such as a seeded
/// system team's name.
/// </summary>
public interface ITerminology
{
    /// <summary>
    /// <paramref name="text"/> with the current UI culture's term replacements applied; unchanged when the deployment
    /// configures none. For display only: never store or compare the result.
    /// </summary>
    string Apply(string text);
}
