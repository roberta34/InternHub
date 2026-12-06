using FluentAssertions;
using InternHub.Web.Shell.Authentication;
using InternHub.Web.Shell.Navigation;

namespace InternHub.Web.Tests;

public class AuthenticationUiNavigationTests
{
    [Theory]
    [InlineData(UserRole.Student, "/offers")]
    [InlineData(UserRole.Recruiter, "/recruiter/postings")]
    [InlineData(UserRole.Admin, "/insights")]
    public void GivenAuthenticatedRole_When_SelectingLanding_Then_UsesRequiredDestination(
        UserRole role,
        string destination)
    {
        AuthenticationUiNavigation.LandingRouteFor(role).Should().Be(destination);
    }

    [Theory]
    [InlineData("/applications", "https://internhub.test/applications")]
    [InlineData("/applications?page=2", "https://internhub.test/applications?page=2")]
    public void GivenSameOriginReturnUrl_WhenValidated_Then_AllowsLocalDestination(
        string returnUrl,
        string expected)
    {
        var isSafe = AuthenticationUiNavigation.TryGetSafeReturnUrl(
            returnUrl,
            "https://internhub.test/",
            out var safeReturnUrl);

        isSafe.Should().BeTrue();
        safeReturnUrl.Should().Be(expected);
    }

    [Theory]
    [InlineData("//attacker.test/path")]
    [InlineData("/\\attacker.test/path")]
    [InlineData("https://attacker.test/path")]
    [InlineData("/sign-in?returnUrl=%2Fapplications")]
    [InlineData("/register")]
    public void GivenUnsafeOrLoopingReturnUrl_WhenValidated_Then_RejectsDestination(
        string returnUrl)
    {
        var isSafe = AuthenticationUiNavigation.TryGetSafeReturnUrl(
            returnUrl,
            "https://internhub.test/",
            out var safeReturnUrl);

        isSafe.Should().BeFalse();
        safeReturnUrl.Should().BeEmpty();
    }

    [Fact]
    public void GivenApplicationMountedAtPath_WhenReturnUrlEscapesBase_Then_RejectsDestination()
    {
        var isSafe = AuthenticationUiNavigation.TryGetSafeReturnUrl(
            "/applications",
            "https://internhub.test/portal/",
            out _);

        isSafe.Should().BeFalse();
    }
}
