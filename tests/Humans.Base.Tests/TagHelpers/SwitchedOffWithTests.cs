using AwesomeAssertions;
using Humans.Base.Attributes;
using Humans.Base.Hosting;
using Humans.Base.Interfaces;
using Humans.Base.TagHelpers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Razor.TagHelpers;
using Xunit;

namespace Humans.Base.Tests.TagHelpers;

/// <summary>
/// Another section's feature hosted here (<see cref="SwitchedOffWithAttribute"/>) goes with either section. This test
/// assembly is the hosting section and Base the other.
/// </summary>
public class SwitchedOffWithTests
{
    private static readonly string Host = SectionSwitchboard.SectionNameOf(typeof(SwitchedOffWithTests));
    private static readonly string Other = SectionSwitchboard.SectionNameOf(typeof(SectionRoutes));

    private sealed class MembersController
    {
        public void Members() { }

        [SwitchedOffWith(typeof(SectionRoutes))]
        public void ProvisionEmail() { }

        [SectionPart("Manage")]
        [SwitchedOffWith(typeof(SectionRoutes))]
        public void Manage() { }
    }

    private static string SwitchOf(string action) =>
        SectionSwitchboard.SwitchNameOf(typeof(MembersController), typeof(MembersController).GetMethod(action));

    private static HashSet<string> Off(params string[] switches) => new(switches, StringComparer.OrdinalIgnoreCase);

    [HumansFact]
    public void SwitchNameOf_SwitchedOffWithAction_JoinsOtherSection()
    {
        SwitchOf("ProvisionEmail").Should().Be($"{Host}+{Other}");
        SwitchOf("Manage").Should().Be($"{Host}/Manage+{Other}");
        SwitchOf("Members").Should().Be(Host);
    }

    [HumansFact]
    public void IsSwitchedOff_JoinedSwitch_OffWithEitherSection()
    {
        Off(Other).IsSwitchedOff(SwitchOf("ProvisionEmail")).Should().BeTrue();
        Off(Host).IsSwitchedOff(SwitchOf("ProvisionEmail")).Should().BeTrue();
        Off("Cantina").IsSwitchedOff(SwitchOf("ProvisionEmail")).Should().BeFalse();
        Off(Other).IsSwitchedOff(SwitchOf("Members")).Should().BeFalse();
    }

    [HumansFact]
    public void IsSwitchedOff_JoinedPart_OffWithPartOrSections()
    {
        Off($"{Host}/Manage").IsSwitchedOff(SwitchOf("Manage")).Should().BeTrue();
        Off(Host).IsSwitchedOff(SwitchOf("Manage")).Should().BeTrue();
        Off(Other).IsSwitchedOff(SwitchOf("Manage")).Should().BeTrue();
        Off($"{Host}/Other").IsSwitchedOff(SwitchOf("Manage")).Should().BeFalse();
    }

    private static HttpContext Request(params string[] switchedOff)
    {
        var request = new DefaultHttpContext();
        request.SetSwitchedOffSections(Off(switchedOff));
        return request;
    }

    [HumansFact]
    public void IsSwitchedOn_OtherSectionOff_ReturnsFalse()
    {
        Request(Other).IsSwitchedOn(typeof(SectionRoutes)).Should().BeFalse();
        Request(Host).IsSwitchedOn(typeof(SectionRoutes)).Should().BeTrue();
        new DefaultHttpContext().IsSwitchedOn(typeof(SectionRoutes)).Should().BeTrue();
    }

    private static TagHelperOutput Cell(HttpContext request)
    {
        var output = new TagHelperOutput("td", [],
            (_, _) => Task.FromResult<TagHelperContent>(new DefaultTagHelperContent()));
        output.Content.SetContent("username@example.org");
        new HideWithSectionTagHelper { Section = typeof(SectionRoutes), ViewContext = new ViewContext { HttpContext = request } }
            .Process(new TagHelperContext([], new Dictionary<object, object>(), "cell"), output);
        return output;
    }

    [HumansFact]
    public void Process_SectionOff_DropsElement()
    {
        var output = Cell(Request(Other));

        output.TagName.Should().BeNull();
        output.Content.GetContent().Should().BeEmpty();
    }

    [HumansFact]
    public void Process_SectionOn_KeepsElement()
    {
        var output = Cell(Request(Host));

        output.TagName.Should().Be("td");
        output.Content.GetContent().Should().Be("username@example.org");
    }
}
