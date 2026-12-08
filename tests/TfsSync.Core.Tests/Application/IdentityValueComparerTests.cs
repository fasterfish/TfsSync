using TfsSync.Core.Application.Sync;

namespace TfsSync.Core.Tests.Application;

public sealed class IdentityValueComparerTests
{
    [Theory]
    [InlineData("Ivanov Ivan <DOMAIN\\i.ivanov>")]
    [InlineData("Ivanov Ivan <i.ivanov@corp.local>")]
    [InlineData("  ivanov   IVAN  <DOMAIN\\I.IVANOV>")]
    public void AreEquivalent_DisplayNameMatchesTfsIdentity_ReturnsTrue(string current)
    {
        IdentityValueComparer.AreEquivalent(current, "Ivanov Ivan").ShouldBeTrue();
    }

    [Theory]
    [InlineData("Ivanov Ivan <DOMAIN\\i.ivanov>", "  Ivanov   Ivan  ")]
    [InlineData("Ivanov Ivan <i.ivanov@corp.local>", "ivanov ivan")]
    public void AreEquivalent_CaseAndWhitespaceDifferences_ReturnsTrue(string current, string desired)
    {
        IdentityValueComparer.AreEquivalent(current, desired).ShouldBeTrue();
    }

    [Fact]
    public void AreEquivalent_DifferentDisplayName_ReturnsFalse()
    {
        IdentityValueComparer.AreEquivalent("Petrov Petr <DOMAIN\\p.petrov>", "Ivanov Ivan")
            .ShouldBeFalse();
    }

    [Fact]
    public void AreEquivalent_SameDisplayDifferentFullIdentity_ReturnsFalse()
    {
        IdentityValueComparer.AreEquivalent(
                "Ivanov Ivan <DOMAIN\\user1>",
                "Ivanov Ivan <DOMAIN\\user2>")
            .ShouldBeFalse();
    }

    [Fact]
    public void AreEquivalent_SameFullIdentityIgnoringCase_ReturnsTrue()
    {
        IdentityValueComparer.AreEquivalent(
                "Ivanov Ivan <DOMAIN\\user1>",
                "ivanov ivan <domain\\USER1>")
            .ShouldBeTrue();
    }

    [Theory]
    [InlineData("Ivanov Ivan <DOMAIN\\i.ivanov>", null)]
    [InlineData("Ivanov Ivan <DOMAIN\\i.ivanov>", "")]
    [InlineData("Ivanov Ivan <DOMAIN\\i.ivanov>", "   ")]
    [InlineData(null, "Ivanov Ivan")]
    [InlineData("", "Ivanov Ivan")]
    public void AreEquivalent_IdentityToEmptyTransition_ReturnsFalse(string? current, string? desired)
    {
        IdentityValueComparer.AreEquivalent(current, desired).ShouldBeFalse();
    }

    [Fact]
    public void AreEquivalent_BothEmpty_ReturnsTrue()
    {
        IdentityValueComparer.AreEquivalent(null, "").ShouldBeTrue();
    }

    [Theory]
    [InlineData("Value <abc>", "Value")]
    [InlineData("Value <not an account>", "Value")]
    public void AreEquivalent_NonIdentityAngleBrackets_ReturnsFalse(string current, string desired)
    {
        IdentityValueComparer.IsIdentityValue(current).ShouldBeFalse();
        IdentityValueComparer.AreEquivalent(current, desired).ShouldBeFalse();
    }

    [Fact]
    public void IsIdentityValue_TfsRendering_ReturnsTrue()
    {
        IdentityValueComparer.IsIdentityValue("Ivanov Ivan <DOMAIN\\i.ivanov>").ShouldBeTrue();
        IdentityValueComparer.IsIdentityValue("Ivanov Ivan <i.ivanov@corp.local>").ShouldBeTrue();
    }
}
