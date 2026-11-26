using System.Security.Claims;
using AwesomeAssertions;
using Humans.Base.Interfaces;
using Humans.Base.Models;
using Humans.Base.ViewComponents;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewComponents;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Humans.Base.Tests.ViewComponents;

public class ThingsToDoViewComponentTests
{
    [HumansFact]
    public async Task Items_KeepTheirEntryKey_ThroughTheDoneState()
    {
        var contributor = Substitute.For<ISectionThingsToDo>();
        contributor.EntriesAsync(Arg.Any<IServiceProvider>(), Arg.Any<ClaimsPrincipal>(), Arg.Any<CancellationToken>())
            .Returns(new[]
            {
                new ThingsToDoEntry("profile", "Profile", "icon", RawHref: "/Profile", Weight: 1),
                new ThingsToDoEntry("shift-info", "Shift info", "icon", RawHref: "/ShiftInfo", Weight: 2) { IsDone = true },
            });
        var component = new ThingsToDoViewComponent([contributor], Substitute.For<IServiceProvider>(),
            NullLogger<ThingsToDoViewComponent>.Instance)
        {
            ViewComponentContext = new ViewComponentContext
            {
                ViewContext = new ViewContext { HttpContext = new DefaultHttpContext() },
            },
        };

        var model = (await component.InvokeAsync()).Should().BeOfType<ViewViewComponentResult>().Which.ViewData!.Model
            .Should().BeOfType<ThingsToDoViewModel>().Which;

        model.Items.Select(i => i.Key).Should().Equal("profile", "shift-info");
        model.Items[1].ActionUrl.Should().BeNull("a done item drops its action, so only the key still names it");
    }
}
