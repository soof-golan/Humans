using AwesomeAssertions;
using Humans.Base.Interfaces;

namespace Humans.Settings.Tests;

public sealed class SectionChromeTests
{
    [HumansFact]
    public void Components_ReturnsTheUserMenuLinkAndTheActiveEventName()
    {
        var components = ((ISectionChrome)new Section()).Components().ToList();

        components.Select(c => c.Slot).Should().BeEquivalentTo([ChromeSlots.UserMenu, ChromeSlots.HeaderBrand]);
    }
}
