using AwesomeAssertions;
using Humans.Web.Extensions;
using Xunit;

namespace Humans.Web.Tests.Authorization;

public sealed class PretixPublicNameTests
{
    [HumansTheory]
    [InlineData("Sparkle", "Sparkle")]
    [InlineData("  Ada  Lovelace ", "Ada")]
    [InlineData("ada@example.org", null)]
    [InlineData("   ", null)]
    [InlineData(null, null)]
    public void PublicName_KeepsFirstWordOnly(string? accountName, string? expected) =>
        PretixSignInExtensions.PublicName(accountName).Should().Be(expected);
}
