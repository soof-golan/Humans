using Humans.Base.Interfaces;
using Humans.Base.Localization;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace Humans.Base.Extensions;

/// <summary>
/// The one way display text that is not a resx string reaches the deployment's <see cref="ITerminology"/>:
/// <c>@Html.Terms("Visible to volunteers")</c> in a view, <c>HttpContext.Terms(label)</c> in a view component.
/// See <c>docs/features/global/deployment-terminology.md</c>.
/// </summary>
/// <remarks>
/// Plain text in, plain text out: Razor encodes the result like any other string. A host that registers no
/// <see cref="ITerminology"/> (a section's view tests) gets the stock text: unchanged, but for a named term
/// (<c>{term:guide-entry}</c>), which becomes its stock word.
/// </remarks>
public static class TerminologyExtensions
{
    /// <summary><paramref name="text"/> in the deployment's words. Never pass text a person typed.</summary>
    public static string Terms(this IHtmlHelper html, string text)
    {
        ArgumentNullException.ThrowIfNull(html);
        return html.ViewContext.HttpContext.Terms(text);
    }

    /// <inheritdoc cref="Terms(IHtmlHelper, string)"/>
    public static string Terms(this HttpContext? context, string text) =>
        string.IsNullOrEmpty(text) || context?.RequestServices?.GetService(typeof(ITerminology)) is not ITerminology terminology
            ? NamedTerms.Resolve(text)
            : terminology.Apply(text);
}
