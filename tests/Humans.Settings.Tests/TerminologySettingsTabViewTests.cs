using System.Text.Encodings.Web;
using AwesomeAssertions;
using Humans.Base;
using Humans.Settings.Services;
using Humans.Settings.ViewComponents;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Razor;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Humans.Settings.Tests;

/// <summary>
/// The tab is where stored words are shown back to an editor, so it is the first place a hostile value would run.
/// Rendered through the real Razor view.
/// </summary>
public sealed class TerminologySettingsTabViewTests
{
    private const string Payload = "\"><img src=x onerror=alert(1)>";

    private static TerminologyTabViewModel Model(bool germanOpen = true) => new("kiezburn",
    [
        new TerminologyRow("Shifts", "Co-create", TerminologyRowSource.File, "Co-create"),
        new TerminologyRow(Payload, Payload, TerminologyRowSource.Added),
    ],
    [
        new TerminologyTabLanguage(
            new TerminologyLanguage(
                "en",
                [
                    new TerminologyRow("volunteer", "co-creator", TerminologyRowSource.File, "co-creator"),
                    new TerminologyRow(Payload, Payload, TerminologyRowSource.Edited, Payload),
                    new TerminologyRow("barrio", "", TerminologyRowSource.Removed, "Kiez"),
                ],
                [new TerminologyRow(Payload, Payload, TerminologyRowSource.Added, null, Payload)],
                [new TerminologyPreview("Nav_Shifts", Payload, Payload)])
            {
                Named =
                [
                    new TerminologyNamedTerm("guide-entry", TerminologyRowSource.Edited,
                    [
                        new TerminologyNamedForm("one", Payload, Payload, Payload),
                        new TerminologyNamedForm("other", "", "events"),
                    ]),
                ],
            },
            "English", Open: true),
        new TerminologyTabLanguage(new TerminologyLanguage("de", [], [], []), "Deutsch", germanOpen),
        new TerminologyTabLanguage(new TerminologyLanguage("nl", [], [], []), "Nederlands", Open: false),
    ]);

    [HumansFact]
    public async Task EveryStoredValueIsRenderedEncoded()
    {
        var html = await RenderAsync(Model());

        html.Should().NotContain("<img").And.NotContain("onerror=alert(1)>");
        html.Should().Contain(HtmlEncoder.Default.Encode(Payload));
    }

    [HumansFact]
    public async Task TheTabShowsEachLanguage_WithItsRowsTheirSourceAndAPostBackPerLanguage()
    {
        var html = await RenderAsync(Model(germanOpen: true));

        html.Should().Contain("English").And.Contain("Deutsch").And.Contain("Nederlands");
        // English and German start open, the rest collapsed.
        html.Split("<details class=\"card mb-3\" open").Should().HaveCount(3);
        html.Should().Contain("name=\"termFrom\" value=\"volunteer\"").And.Contain("name=\"termTo\" value=\"co-creator\"");
        html.Should().Contain("shipped").And.Contain("edited").And.Contain("switched off").And.Contain("added");
        html.Should().Contain("name=\"__RequestVerificationToken\"");
        html.Should().Contain("<code>kiezburn</code>");
        // Rows are added by cloning a template, never by building markup from text.
        html.Should().Contain("template.content.cloneNode(true)").And.NotContain("innerHTML");
        html.Should().Contain("<tbody id=\"terminology-en-terms\">").And.Contain("<template id=\"terminology-en-term-row\">")
            .And.Contain("data-terminology-add=\"terminology-en-term-row\" data-terminology-body=\"terminology-en-terms\"");
        html.Should().NotContain("onclick=");
        // A named term: one row per form, posted as parallel fields, the stock word as the hint.
        html.Should().Contain("Named terms").And.Contain("name=\"namedTerm\" value=\"guide-entry\"")
            .And.Contain("name=\"namedForm\" value=\"other\"").And.Contain("placeholder=\"events\"")
            .And.Contain(">plural<");
        // The address map has its own block, with its own post.
        html.Should().Contain("Addresses").And.Contain("name=\"pathFrom\" value=\"Shifts\"")
            .And.Contain("name=\"pathTo\" value=\"Co-create\"").And.Contain("Sign-in and Settings cannot be renamed");
    }

    [HumansFact]
    public void TheComponent_OpensEnglishGermanAndTheLanguageJustSaved()
    {
        var editor = Substitute.For<ITerminologyEditService>();
        editor.Describe(Arg.Any<string>()).Returns(call => new TerminologyLanguage(call.Arg<string>(), [], [], []));
        editor.DescribePaths().Returns([new TerminologyRow("Shifts", "Co-create", TerminologyRowSource.File)]);
        var http = new DefaultHttpContext();
        http.Request.QueryString = new QueryString("?lang=nl");
        var sut = new TerminologySettingsTabViewComponent(editor, new ConfigurationBuilder().Build())
        {
            ViewComponentContext = new Microsoft.AspNetCore.Mvc.ViewComponents.ViewComponentContext
            {
                ViewContext = new ViewContext { HttpContext = http },
            },
        };

        var model = (TerminologyTabViewModel)
            ((Microsoft.AspNetCore.Mvc.ViewComponents.ViewViewComponentResult)sut.Invoke()).ViewData!.Model!;

        model.ShippedFile.Should().BeNull();
        model.Languages.Select(l => l.Words.Culture).Should().StartWith(["en", "de"]).And.HaveCount(7);
        model.Languages.Where(l => l.Open).Select(l => l.Words.Culture).Should().BeEquivalentTo("en", "de", "nl");
    }

    private static async Task<string> RenderAsync(TerminologyTabViewModel model)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ApplicationName = typeof(TerminologySettingsTabViewTests).Assembly.GetName().Name,
            EnvironmentName = "Testing",
        });
        builder.Services.AddLocalization();
        builder.Services.AddHttpContextAccessor();
        builder.Services.AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider());
        builder.Services.AddControllersWithViews()
            .AddApplicationPart(typeof(SettingsResource).Assembly)
            .AddApplicationPart(typeof(SharedResource).Assembly);
        var url = Substitute.For<IUrlHelper>();
        url.Action(Arg.Any<UrlActionContext>()).Returns("/Settings/Terminology/en");
        var urls = Substitute.For<IUrlHelperFactory>();
        urls.GetUrlHelper(Arg.Any<ActionContext>()).Returns(url);
        builder.Services.AddSingleton(urls);
        await using var app = builder.Build();
        using var scope = app.Services.CreateScope();
        var services = scope.ServiceProvider;
        var result = services.GetRequiredService<IRazorViewEngine>()
            .GetView(null, "/Views/Shared/Components/TerminologySettingsTab/Default.cshtml", isMainPage: false);
        result.Success.Should().BeTrue();
        var http = new DefaultHttpContext { RequestServices = services };
        var action = new ActionContext(http, new RouteData(), new Microsoft.AspNetCore.Mvc.Abstractions.ActionDescriptor());
        var data = new ViewDataDictionary(services.GetRequiredService<IModelMetadataProvider>(), new ModelStateDictionary())
        {
            Model = model,
        };
        using var writer = new StringWriter();
        var context = new ViewContext(action, result.View!, data,
            new TempDataDictionary(http, Substitute.For<ITempDataProvider>()), writer, new HtmlHelperOptions());

        await result.View!.RenderAsync(context);

        return writer.ToString();
    }
}
