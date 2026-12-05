using FluentAssertions;
using InternHub.Web.Shell.Authentication;

namespace InternHub.Web.Tests;

public class CurrentUserProfileMapperTests
{
    [Theory]
    [InlineData("Student")]
    [InlineData("Recruiter")]
    [InlineData("Admin")]
    public void Given_KnownRoleAndConsistentIdentity_When_Mapped_Then_AuthenticatesUser(string role)
    {
        var profile = role switch
        {
            "Student" => new CurrentUserResponse(
                Guid.NewGuid(), role, Guid.NewGuid(), null, "Demo Student", "student@demo.test"),
            "Recruiter" => new CurrentUserResponse(
                Guid.NewGuid(), role, null, Guid.NewGuid(), "Demo Recruiter", "recruiter@demo.test"),
            _ => new CurrentUserResponse(
                Guid.NewGuid(), role, null, null, null, "admin@demo.test")
        };

        var result = CurrentUserProfileMapper.Map(profile);

        result.IsSuccess.Should().BeTrue();
        result.Value!.IsAuthenticated.Should().BeTrue();
        result.Value.Role!.Value.ToString().Should().Be(role);
    }

    [Theory]
    [InlineData("Owner")]
    [InlineData("0")]
    [InlineData("student")]
    public void Given_UnknownRole_When_Mapped_Then_RejectsIdentity(string role)
    {
        var result = CurrentUserProfileMapper.Map(new CurrentUserResponse(
            Guid.NewGuid(), role, null, null, null, null));

        result.IsSuccess.Should().BeFalse();
    }

    [Fact]
    public void Given_StudentWithRecruiterId_When_Mapped_Then_RejectsIdentity()
    {
        var result = CurrentUserProfileMapper.Map(new CurrentUserResponse(
            Guid.NewGuid(), "Student", Guid.NewGuid(), Guid.NewGuid(), null, null));

        result.IsSuccess.Should().BeFalse();
    }

    [Fact]
    public void Given_EmptyAccountId_When_Mapped_Then_RejectsIdentity()
    {
        var result = CurrentUserProfileMapper.Map(new CurrentUserResponse(
            Guid.Empty, "Admin", null, null, null, null));

        result.IsSuccess.Should().BeFalse();
    }
}
