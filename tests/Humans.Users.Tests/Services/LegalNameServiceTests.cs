using System.Reflection;
using AwesomeAssertions;
using Humans.Users.Contracts;
using Humans.Users.Controllers;
using Humans.Users.Services;
using Humans.Users.Tests.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Humans.Users.Tests.Services;

/// <summary>Kiez Burn fork: the member and the Board see a legal name; anyone else reveals it, audited.</summary>
public sealed class LegalNameServiceTests
{
    private readonly FakeUserDirectory _users = new();
    private readonly FakeBoardRoles _roles = new();
    private readonly RecordingAuditLog _audit = new();
    private readonly LegalNameService _sut;

    public LegalNameServiceTests() => _sut = new LegalNameService(_users, _audit);

    private static CancellationToken Ct => Xunit.TestContext.Current.CancellationToken;

    private Task<bool> CanViewAsync(Guid subject, Guid? viewer) =>
        LegalNameService.CanViewDirectlyAsync(_users, _roles, subject, viewer, Ct);

    [HumansFact]
    public async Task CanViewDirectly_NonBoardAdmin_ReturnsFalse()
    {
        var subject = _users.Add("Ada", "Lovelace");
        var admin = _users.Add();

        (await CanViewAsync(subject, admin)).Should().BeFalse();
    }

    [HumansFact]
    public async Task CanViewDirectly_BoardMember_ReturnsTrue()
    {
        var subject = _users.Add("Ada", "Lovelace");
        var board = _users.Add();
        _roles.Board.Add(board);

        (await CanViewAsync(subject, board)).Should().BeTrue();
    }

    [HumansFact]
    public async Task CanViewDirectly_Subject_ReturnsTrue()
    {
        var subject = _users.Add("Ada", "Lovelace");

        (await CanViewAsync(subject, subject)).Should().BeTrue();
    }

    // A merged-away session is the survivor: its Board seat counts.
    [HumansFact]
    public async Task CanViewDirectly_MergedAwayBoardSession_ReturnsTrue()
    {
        var subject = _users.Add("Ada", "Lovelace");
        var survivor = _users.Add();
        var merged = Guid.NewGuid();
        _users.Alias(merged, survivor);
        _roles.Board.Add(survivor);

        (await CanViewAsync(subject, merged)).Should().BeTrue();
    }

    [HumansFact]
    public async Task CanViewDirectly_NoViewer_ReturnsFalse()
    {
        var subject = _users.Add("Ada", "Lovelace");

        (await CanViewAsync(subject, null)).Should().BeFalse();
        (await CanViewAsync(subject, Guid.NewGuid())).Should().BeFalse();
    }

    [HumansFact]
    public async Task Reveal_ReturnsTheLegalName()
    {
        var subject = _users.Add("Ada", "Lovelace");

        (await _sut.RevealAsync(subject, Guid.NewGuid(), Ct)).Should().Be("Ada Lovelace");
    }

    // The entry names subject and actor but never the name itself: the audit log has a wider audience.
    [HumansFact]
    public async Task Reveal_AuditsTheLookWithoutTheName()
    {
        var subject = _users.Add("Ada", "Lovelace");
        var actor = Guid.NewGuid();

        await _sut.RevealAsync(subject, actor, Ct);

        _audit.Entries.Should().ContainSingle().Which.Should().Match<(string Action, Guid Subject, string Description, Guid Actor)>(e =>
            e.Action == "LegalNameRevealed" && e.Subject == subject && e.Actor == actor
            && !e.Description.Contains("Lovelace", StringComparison.Ordinal));
    }

    [HumansFact]
    public async Task Reveal_MergedAwayId_AuditsTheSurvivor()
    {
        var survivor = _users.Add("Ada", "Lovelace");
        var merged = Guid.NewGuid();
        _users.Alias(merged, survivor);

        await _sut.RevealAsync(merged, Guid.NewGuid(), Ct);

        _audit.Entries.Should().ContainSingle().Which.Subject.Should().Be(survivor);
    }

    [HumansFact]
    public async Task Reveal_NothingOnFile_AuditsNothing()
    {
        var blank = _users.Add();

        (await _sut.RevealAsync(blank, Guid.NewGuid(), Ct)).Should().BeNull();
        (await _sut.RevealAsync(Guid.NewGuid(), Guid.NewGuid(), Ct)).Should().BeNull();
        _audit.Entries.Should().BeEmpty();
    }

    [HumansFact]
    public void RevealEndpoint_IsAntiforgeryPostUnderUsersRead()
    {
        var action = typeof(ProfileViewController).GetMethod(nameof(ProfileViewController.RevealLegalName))!;

        action.GetCustomAttribute<AuthorizeAttribute>()!.Policy.Should().Be(UsersPolicies.Read);
        action.GetCustomAttribute<ValidateAntiForgeryTokenAttribute>().Should().NotBeNull();
        action.GetCustomAttribute<HttpPostAttribute>().Should().NotBeNull();
    }
}
