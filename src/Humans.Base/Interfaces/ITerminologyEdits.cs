using Humans.Base.Localization;

namespace Humans.Base.Interfaces;

/// <summary>
/// The Shell's side of editing the deployment's terminology: Settings stores the edits and validates them, the Shell
/// owns the matcher and the resource sets. The words in effect are <see cref="TerminologyWords.Layer"/> of
/// <see cref="Shipped"/> and <see cref="Edits"/>.
/// </summary>
public interface ITerminologyEdits
{
    /// <summary>The file <c>Branding:Terminology</c> names; empty when none is configured.</summary>
    TerminologyWords Shipped { get; }

    TerminologyWords Edits { get; }

    /// <summary>Replaces the edits and rebuilds the matcher, so the next string resolved uses them. Stores nothing.</summary>
    void SetEdits(TerminologyWords edits);

    /// <summary>
    /// The resx text of <paramref name="key"/> (<c>Key</c> or <c>ResourceSet:Key</c>) in <paramref name="culture"/>,
    /// with no terminology applied. Null when no resource set has the key.
    /// </summary>
    string? StockText(string culture, string key);

    /// <summary>As <see cref="StockText"/>, with the words in effect applied.</summary>
    string? Text(string culture, string key);
}
