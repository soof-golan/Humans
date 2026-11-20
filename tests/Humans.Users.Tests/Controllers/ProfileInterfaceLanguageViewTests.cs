using AwesomeAssertions;
using Humans.Base.Extensions;
using Humans.Base.ViewComponents;
using Humans.Users.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Razor;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Humans.Users.Tests.Controllers;

/// <summary>
/// The member's language choice lives on their own profile, not the top nav. It reuses the Shell's culture switch
/// rather than an endpoint of its own.
/// </summary>
public class ProfileInterfaceLanguageViewTests
{
    [HumansFact]
    public async Task TheField_OffersEverySupportedCulture_WithTheCurrentOneSelected()
    {
        using var culture = new CultureScope("de");

        var (html, _) = await RenderAsync();

        html.Should().Contain("<select class=\"form-select\" id=\"interface-language\" name=\"culture\">");
        html.Should().Contain("<label class=\"form-label small\" for=\"interface-language\">");
        foreach (var code in CultureCatalog.SupportedCultureCodes)
            html.Should().Contain($"<option value=\"{code}\"");
        html.Should().Contain("<option value=\"de\" selected=\"selected\">");
        html.Split("selected=\"selected\"").Should().HaveCount(2);
    }

    [HumansFact]
    public async Task TheForm_PostsToTheExistingLanguageEndpoint_AndComesBackToThePage()
    {
        var (html, url) = await RenderAsync();

        url.Received().Action(Arg.Is<UrlActionContext>(c =>
            c.Controller == "Language" && c.Action == "SetLanguage"));
        html.Should().Contain("method=\"post\"");
        html.Should().Contain("name=\"returnUrl\" value=\"/Profile/Me\"");
        html.Should().Contain("__RequestVerificationToken");
    }

    private static async Task<(string Html, IUrlHelper Url)> RenderAsync()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ApplicationName = typeof(ProfileInterfaceLanguageViewTests).Assembly.GetName().Name,
            EnvironmentName = "Testing",
        });
        builder.Services.AddLocalization();
        builder.Services.AddSingleton(Substitute.For<IUserService>());
        builder.Services.AddHttpContextAccessor();
        builder.Services.AddControllersWithViews()
            .AddApplicationPart(typeof(UsersResource).Assembly)
            .AddApplicationPart(typeof(HumanViewComponent).Assembly);
        var url = Substitute.For<IUrlHelper>();
        url.Action(Arg.Any<UrlActionContext>()).Returns("/Language/SetLanguage");
        var urls = Substitute.For<IUrlHelperFactory>();
        urls.GetUrlHelper(Arg.Any<ActionContext>()).Returns(url);
        builder.Services.AddSingleton(urls);
        await using var app = builder.Build();
        using var scope = app.Services.CreateScope();
        var services = scope.ServiceProvider;
        var result = services.GetRequiredService<IRazorViewEngine>()
            .GetView(null, "/Views/Shared/_InterfaceLanguage.cshtml", isMainPage: false);
        result.Success.Should().BeTrue();
        var http = new DefaultHttpContext { RequestServices = services };
        http.Request.Path = "/Profile/Me";
        var action = new ActionContext(http, new RouteData(), new Microsoft.AspNetCore.Mvc.Abstractions.ActionDescriptor());
        var data = new ViewDataDictionary(services.GetRequiredService<IModelMetadataProvider>(), new ModelStateDictionary());
        using var writer = new StringWriter();
        var context = new ViewContext(action, result.View!, data,
            new TempDataDictionary(http, Substitute.For<ITempDataProvider>()), writer, new HtmlHelperOptions());

        await result.View!.RenderAsync(context);

        return (writer.ToString(), url);
    }
}
