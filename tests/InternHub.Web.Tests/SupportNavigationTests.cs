using FluentAssertions;
using InternHub.Web.Shell.Authentication;
using InternHub.Web.Shell.Navigation;
using InternHub.Web.Shell.Support;

namespace InternHub.Web.Tests;

public class SupportNavigationTests
{
    public static TheoryData<SupportNavigationStatus> RestrictedStatuses =>
        new(SupportNavigationStatus.Active, SupportNavigationStatus.Reconnecting);

    [Theory]
    [MemberData(nameof(RestrictedStatuses))]
    public void Given_AdminSupportState_When_GettingNavigation_Then_OnlyReadOnlyRoutesAreAvailable(
        SupportNavigationStatus status)
    {
        var admin = new CurrentUserState(true, "Admin name", UserRole.Admin);
        var supportState = new TestSupportNavigationState(status);

        NavigationDefinitions.ForUser(admin, supportState).Should().Equal(
            new NavigationItem("Support profile", AppRoutes.AdminSupportProfile),
            new NavigationItem("Applications", AppRoutes.AdminSupportApplications));
    }

    [Fact]
    public void Given_InactiveSupportState_When_GettingAdminNavigation_Then_AdminRoutesRemainAvailable()
    {
        var admin = new CurrentUserState(true, "Admin name", UserRole.Admin);
        var supportState = new TestSupportNavigationState();

        NavigationDefinitions.ForUser(admin, supportState).Should()
            .Equal(NavigationDefinitions.ForRole(UserRole.Admin));
    }

    [Fact]
    public void Given_ActiveSupportState_When_CheckingRoutes_Then_OnlySupportRoutesAreAllowed()
    {
        var admin = new CurrentUserState(true, "Admin name", UserRole.Admin);
        var supportState = new TestSupportNavigationState(SupportNavigationStatus.Active);

        supportState.CanNavigateTo(admin, AppRoutes.AdminSupportProfile).Should().BeTrue();
        supportState.CanNavigateTo(admin, AppRoutes.AdminSupportApplications).Should().BeTrue();
        supportState.CanNavigateTo(admin, AppRoutes.AdminStudents).Should().BeFalse();
        supportState.CanNavigateTo(admin, AppRoutes.StudentProfile).Should().BeFalse();
    }

    [Fact]
    public void Given_ActiveSupportState_When_GettingStudentNavigation_Then_StudentIsNotReidentified()
    {
        var student = new CurrentUserState(true, "Student name", UserRole.Student);
        var supportState = new TestSupportNavigationState(SupportNavigationStatus.Active);

        NavigationDefinitions.ForUser(student, supportState).Should()
            .Equal(NavigationDefinitions.ForRole(UserRole.Student));
    }
}
