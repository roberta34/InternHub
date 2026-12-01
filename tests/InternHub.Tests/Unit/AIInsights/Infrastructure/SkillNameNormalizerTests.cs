using FluentAssertions;
using InternHub.Api.Infrastructure.AI.Insights;

namespace InternHub.Tests.Unit.AIInsights.Infrastructure;

public sealed class SkillNameNormalizerTests
{
    [Theory]
    [InlineData("Docker", "docker")]
    [InlineData("  Docker  ", "docker")]
    [InlineData("SQL   Server", "sql server")]
    [InlineData("REST\tAPI", "rest api")]
    [InlineData("C#", "c#")]
    [InlineData("C++", "c++")]
    [InlineData(".NET", ".net")]
    [InlineData("Node.js", "node.js")]
    [InlineData("CI/CD", "ci/cd")]
    [InlineData("unit_testing", "unit_testing")]
    [InlineData("Docker-Compose", "docker-compose")]
    public void Given_RecognizableSkill_When_Normalizing_Then_ReturnsCanonicalName(
        string skill,
        string expectedSkill)
    {
        // Arrange

        // Act
        var isValid = SkillNameNormalizer.TryNormalize(skill, out var normalizedSkill);

        // Assert
        isValid.Should().BeTrue();
        normalizedSkill.Should().Be(expectedSkill);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("someone@example.com")]
    [InlineData("<script>")]
    [InlineData("drop;table")]
    [InlineData("proiectare usoar\u0103")]
    [InlineData("python\u00a0\u00e9")]
    public void Given_UnknownOrMalformedSkill_When_Normalizing_Then_IsRejected(string? skill)
    {
        // Arrange

        // Act
        var isValid = SkillNameNormalizer.TryNormalize(skill, out var normalizedSkill);

        // Assert
        isValid.Should().BeFalse();
        normalizedSkill.Should().BeEmpty();
    }

    [Theory]
    [InlineData(64, true)]
    [InlineData(65, false)]
    public void Given_SkillLengthAroundLimit_When_Normalizing_Then_AppliesMaximumLength(
        int length,
        bool expectedValid)
    {
        // Arrange
        var skill = new string('a', length);

        // Act
        var isValid = SkillNameNormalizer.TryNormalize(skill, out _);

        // Assert
        isValid.Should().Be(expectedValid);
    }
}
