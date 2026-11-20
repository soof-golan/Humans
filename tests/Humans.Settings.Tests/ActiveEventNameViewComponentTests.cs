using System.Security.Claims;
using AwesomeAssertions;
using Humans.Base.ViewComponents;
using Humans.Settings.Contracts;
using Humans.Settings.Services;
using Humans.Settings.ViewComponents;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Razor;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewComponents;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NodaTime;
using NSubstitute;

namespace Humans.Settings.Tests;

/// <summary>The active event's name in the top nav: members only, nothing without an event, never raw.</summary>
public sealed class ActiveEventNameViewComponentTests
{
    private const string ViewPath = "/Views/Shared/Components/ActiveEventName/Default.cshtml";

    private readonly ISettingsService _settings = Substitute.For<ISettingsService>();

    private static EventSettingsInfo Event(string name) => new(
        Id: Guid.NewGuid(),
        EventName: name,
        Year: 2027,
        TimeZoneId: "Europe/Berlin",
        GateOpeningDate: new LocalDate(2027, 6, 22),
        BuildStartOffset: -5,
        EventEndOffset: 6,
        StrikeEndOffset: 8,
        EarlyEntryCapacity: new Dictionary<int, int>(),
        BarriosEarlyEntryAllocation: null,
        EarlyEntryClose: null);

    private async Task<IViewComponentResult> InvokeAsync(bool signedIn = true)
    {
        var services = new ServiceCollection();
        services.AddScoped(_ => _settings);
        var holder = new SectionSwitches(
            services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(),
            new ExternalLinks(NSubstitute.Substitute.For<IServiceScopeFactory>(), NullLogger<ExternalLinks>.Instance), [],
            NullLogger<SectionSwitches>.Instance);

        var httpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(signedIn ? new ClaimsIdentity([], "Test") : new ClaimsIdentity()),
        };
        var sut = new ActiveEventNameViewComponent(holder)
        {
            ViewComponentContext = new ViewComponentContext
            {
                ViewContext = new ViewContext { HttpContext = httpContext },
            },
        };

        return await sut.InvokeAsync();
    }

    [HumansFact]
    public async Task AMember_GetsTheActiveEventsName()
    {
        _settings.GetActiveEventSettingsAsync(Arg.Any<CancellationToken>()).Returns(Event("Kiez Burn 2027"));

        var result = await InvokeAsync();

        result.Should().BeOfType<ViewViewComponentResult>().Which.ViewData!.Model.Should().Be("Kiez Burn 2027");
    }

    [HumansFact]
    public async Task NoActiveEvent_RendersNothing()
    {
        _settings.GetActiveEventSettingsAsync(Arg.Any<CancellationToken>()).Returns((EventSettingsInfo?)null);

        var result = await InvokeAsync();

        result.Should().BeOfType<ContentViewComponentResult>().Which.Content.Should().BeEmpty();
    }

    [HumansFact]
    public async Task AFailedRead_RendersNothing()
    {
        _settings.GetActiveEventSettingsAsync(Arg.Any<CancellationToken>())
            .Returns<EventSettingsInfo?>(_ => throw new IOException("database down"));

        var result = await InvokeAsync();

        result.Should().BeOfType<ContentViewComponentResult>().Which.Content.Should().BeEmpty();
    }

    [HumansFact]
    public async Task ASignedOutVisitor_GetsNothing_AndNoReadIsMade()
    {
        _settings.GetActiveEventSettingsAsync(Arg.Any<CancellationToken>()).Returns(Event("Kiez Burn 2027"));

        var result = await InvokeAsync(signedIn: false);

        result.Should().BeOfType<ContentViewComponentResult>().Which.Content.Should().BeEmpty();
        await _settings.DidNotReceive().GetActiveEventSettingsAsync(Arg.Any<CancellationToken>());
    }

    /// <summary>The name is admin-entered text.</summary>
    [HumansFact]
    public async Task TheName_IsHtmlEncoded()
    {
        var html = await RenderAsync("<script>alert(1)</script> & \"Burn\"");

        html.Should().NotContain("<script>").And.NotContain("\"Burn\"");
        html.Should().Contain("&lt;script&gt;alert(1)&lt;/script&gt; &amp; &quot;Burn&quot;");
    }

    private static async Task<string> RenderAsync(string name)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ApplicationName = typeof(ActiveEventNameViewComponentTests).Assembly.GetName().Name,
            EnvironmentName = "Testing",
        });
        builder.Services.AddLocalization();
        builder.Services.AddControllersWithViews()
            .AddApplicationPart(typeof(SettingsResource).Assembly)
            .AddApplicationPart(typeof(ChromeSlotViewComponent).Assembly);
        await using var app = builder.Build();
        using var scope = app.Services.CreateScope();
        var services = scope.ServiceProvider;
        var result = services.GetRequiredService<IRazorViewEngine>().GetView(null, ViewPath, isMainPage: false);
        result.Success.Should().BeTrue();
        var http = new DefaultHttpContext { RequestServices = services };
        var action = new ActionContext(http, new RouteData(), new Microsoft.AspNetCore.Mvc.Abstractions.ActionDescriptor());
        var data = new ViewDataDictionary(services.GetRequiredService<IModelMetadataProvider>(), new ModelStateDictionary()) { Model = name };
        using var writer = new StringWriter();
        var context = new ViewContext(action, result.View!, data,
            new TempDataDictionary(http, Substitute.For<ITempDataProvider>()), writer, new HtmlHelperOptions());

        await result.View!.RenderAsync(context);

        return writer.ToString();
    }
}
