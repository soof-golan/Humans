using Humans.Base.Interfaces;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Razor.TagHelpers;

namespace Humans.Base.TagHelpers;

/// <summary>
/// Drops the element while the section a type ships in is switched off for the active event: markup one section
/// renders for another's feature that holds no link to drop it by (<see cref="HideWithLinksTagHelper"/>), such as a
/// column of Google Workspace accounts on a Teams page.
/// </summary>
/// <example><c>&lt;th hide-with-section="@typeof(IGoogleService)"&gt;</c></example>
[HtmlTargetElement("*", Attributes = Attribute)]
public sealed class HideWithSectionTagHelper : TagHelper
{
    private const string Attribute = "hide-with-section";

    /// <summary>Any type of the section, so no view spells its name.</summary>
    [HtmlAttributeName(Attribute)]
    public Type Section { get; set; } = null!;

    [ViewContext]
    [HtmlAttributeNotBound]
    public ViewContext ViewContext { get; set; } = null!;

    public override void Process(TagHelperContext context, TagHelperOutput output)
    {
        if (!ViewContext.HttpContext.IsSwitchedOn(Section))
            output.SuppressOutput();
    }
}
