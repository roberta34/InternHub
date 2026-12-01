using System.Security.Claims;
using FluentAssertions;
using InternHub.Api.Features.AIInsights;

namespace InternHub.Tests.Unit.AIInsights;

public sealed class AiInsightsAuthorizationTests
{
    public static TheoryData<string, ClaimsPrincipal?, bool> Callers => new()
    {
        { "no principal", null, false },
        { "anonymous identity", new ClaimsPrincipal(new ClaimsIdentity()), false },
        { "unauthenticated recruiter claims", Principal(null, new Claim(ClaimTypes.Role, "Recruiter")), false },
        { "recruiter with ClaimTypes.Role", Principal("Test", new Claim(ClaimTypes.Role, "Recruiter")), true },
        { "recruiter with role claim", Principal("Bearer", new Claim("role", "Recruiter")), true },
        { "recruiter in lower case", Principal("Test", new Claim(ClaimTypes.Role, "recruiter")), true },
        { "student", Principal("Test", new Claim(ClaimTypes.Role, "Student")), false },
        { "recruiter and student", Principal("Test", new Claim(ClaimTypes.Role, "Recruiter"), new Claim("role", "Student")), false },
        { "authenticated without role", Principal("Test", new Claim("sub", "someone")), false },
        { "other role", Principal("Test", new Claim(ClaimTypes.Role, "Admin")), false }
    };

    [Theory]
    [MemberData(nameof(Callers))]
    public void Given_Caller_When_CheckingReaderPolicy_Then_OnlyRecruitersWithoutStudentRoleAreAllowed(
        string description,
        ClaimsPrincipal? user,
        bool expectedAllowed)
    {
        // Arrange
        _ = description;

        // Act
        var allowed = AiInsightsAuthorization.IsInsightsReader(user);

        // Assert
        allowed.Should().Be(expectedAllowed);
    }

    private static ClaimsPrincipal Principal(string? authenticationType, params Claim[] claims) =>
        new(new ClaimsIdentity(claims, authenticationType));
}
