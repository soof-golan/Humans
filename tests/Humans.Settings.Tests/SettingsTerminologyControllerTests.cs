using System.Reflection;
using System.Security.Claims;
using AwesomeAssertions;
using Humans.Base.Authorization;
using Humans.Settings.Contracts;
using Humans.Settings.Controllers;
using Humans.Settings.Services;
using Humans.Users.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Extensions.Primitives;
using NSubstitute;
using TestContext = Xunit.TestContext;

namespace Humans.Settings.Tests;

public sealed class SettingsTerminologyControllerTests
{
    private readonly ITerminologyEditService _editor = Substitute.For<ITerminologyEditService>();
    private readonly IUserService _users = Substitute.For<IUserService>();
    private readonly Guid _actorId = Guid.NewGuid();

    private SettingsTerminologyController BuildSut(Dictionary<string, StringValues>? form = null)
    {
        _users.GetUserInfoAsync(_actorId, Arg.Any<CancellationToken>())
            .Returns(UserInfo.Create(new User { Id = _actorId }, [], [], null));
        var http = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(ClaimTypes.NameIdentifier, _actorId.ToString())], "test")),
        };
        http.Request.Form = new FormCollection(form ?? []);
        return new SettingsTerminologyController(_editor, _users)
        {
            ControllerContext = new ControllerContext { HttpContext = http },
            TempData = new TempDataDictionary(http, Substitute.For<ITempDataProvider>()),
        };
    }

    /// <summary>A member who is neither Board nor Admin never reaches an action: the policy sits on the class.</summary>
    [HumansFact]
    public void EveryTerminologyWrite_RequiresBoardOrAdmin_AndAnAntiforgeryToken()
    {
        var controller = typeof(SettingsTerminologyController);

        controller.GetCustomAttribute<AuthorizeAttribute>(inherit: false)!.Policy.Should().Be(PolicyNames.BoardOrAdmin);
        var actions = controller.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);
        actions.Should().NotBeEmpty();
        actions.Should().OnlyContain(action =>
            action.GetCustomAttribute<HttpPostAttribute>() != null
            && action.GetCustomAttribute<ValidateAntiForgeryTokenAttribute>() != null
            && action.GetCustomAttribute<AllowAnonymousAttribute>() == null);
        ((Humans.Settings.Contracts.ISectionSettings)new Section()).Tabs()
            .Single(tab => string.Equals(tab.Key, "terminology", StringComparison.Ordinal))
            .Policy.Should().Be(PolicyNames.BoardOrAdmin);
    }

    [HumansFact]
    public async Task Save_PassesTheRowsAsPosted_KeepingAnEmptyCellInItsRow()
    {
        IReadOnlyList<TerminologyEntryInput>? terms = null, keys = null;
        IReadOnlyList<TerminologyNamedInput>? named = null;
        _editor.SaveAsync(
                "de", Arg.Do<IReadOnlyList<TerminologyEntryInput>>(rows => terms = rows),
                Arg.Do<IReadOnlyList<TerminologyEntryInput>>(rows => keys = rows),
                Arg.Do<IReadOnlyList<TerminologyNamedInput>>(rows => named = rows), _actorId, Arg.Any<CancellationToken>())
            .Returns(new EventSettingsSaveResult(true));
        var sut = BuildSut(new Dictionary<string, StringValues>(StringComparer.Ordinal)
        {
            ["termFrom"] = new(["Barrio", "Freiwillige", "Camp"]),
            ["termTo"] = new(["Kiez", "", "Dorf"]),
            ["keyName"] = new(["Nav_Shifts"]),
            ["keyText"] = new(["Mitgestalten"]),
            ["namedTerm"] = new(["guide-entry", "guide-entry"]),
            ["namedForm"] = new(["one", "other"]),
            ["namedText"] = new(["Workshop", ""]),
        });

        var result = await sut.Save("de", TestContext.Current.CancellationToken);

        named.Should().BeEquivalentTo(
            new TerminologyNamedInput[] { new("guide-entry", "one", "Workshop"), new("guide-entry", "other", "") },
            options => options.WithStrictOrdering());
        terms.Should().BeEquivalentTo(
            new TerminologyEntryInput[] { new("Barrio", "Kiez"), new("Freiwillige", ""), new("Camp", "Dorf") },
            options => options.WithStrictOrdering());
        keys.Should().BeEquivalentTo(new[] { new TerminologyEntryInput("Nav_Shifts", "Mitgestalten") });
        result.Should().BeOfType<RedirectResult>().Which.Url.Should().Be("/Settings?lang=de#terminology");
        sut.TempData[Humans.Base.Constants.TempDataKeys.SuccessMessage].Should().Be("Terminology saved.");
    }

    [HumansFact]
    public async Task ARefusal_TravelsAsAFlash_AndAnUnknownLanguageIsNotEchoedIntoTheRedirect()
    {
        _editor.SaveAsync(default!, default!, default!, default!, default, default)
            .ReturnsForAnyArgs(new EventSettingsSaveResult(false, "Word row 2: no."));
        var sut = BuildSut();

        var result = await sut.Save("x\"><script>", TestContext.Current.CancellationToken);

        result.Should().BeOfType<RedirectResult>().Which.Url.Should().Be("/Settings#terminology");
        sut.TempData[Humans.Base.Constants.TempDataKeys.ErrorMessage].Should().Be("Word row 2: no.");
    }

    [HumansFact]
    public async Task SaveAddresses_PassesTheMapAsPosted_AndARefusalComesBackAsAFlash()
    {
        IReadOnlyList<TerminologyEntryInput>? rows = null;
        _editor.SavePathsAsync(Arg.Do<IReadOnlyList<TerminologyEntryInput>>(posted => rows = posted), _actorId, Arg.Any<CancellationToken>())
            .Returns(new EventSettingsSaveResult(false, "Addresses: /Settings cannot be renamed."));
        var sut = BuildSut(new Dictionary<string, StringValues>(StringComparer.Ordinal)
        {
            ["pathFrom"] = new(["Shifts", "Settings"]),
            ["pathTo"] = new(["Co-create", "Gone"]),
        });

        var result = await sut.SaveAddresses(TestContext.Current.CancellationToken);

        rows.Should().BeEquivalentTo(
            new TerminologyEntryInput[] { new("Shifts", "Co-create"), new("Settings", "Gone") },
            options => options.WithStrictOrdering());
        result.Should().BeOfType<RedirectResult>().Which.Url.Should().Be("/Settings#terminology");
        sut.TempData[Humans.Base.Constants.TempDataKeys.ErrorMessage].Should().Be("Addresses: /Settings cannot be renamed.");
    }

    [HumansFact]
    public async Task Reset_RemovesTheEditsForThatLanguage()
    {
        _editor.ResetAsync("en", _actorId, Arg.Any<CancellationToken>()).Returns(new EventSettingsSaveResult(true));

        var result = await BuildSut().Reset("en", TestContext.Current.CancellationToken);

        await _editor.Received(1).ResetAsync("en", _actorId, Arg.Any<CancellationToken>());
        result.Should().BeOfType<RedirectResult>().Which.Url.Should().Be("/Settings?lang=en#terminology");
    }
}
