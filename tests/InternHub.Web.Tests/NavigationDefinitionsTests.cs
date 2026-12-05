using FluentAssertions;
using InternHub.Web.Shell.Authentication;
using InternHub.Web.Shell.Navigation;

namespace InternHub.Web.Tests;

public class NavigationDefinitionsTests
{
    [Fact]
    public void Given_StudentRole_When_GettingNavigation_Then_ReturnsOfficialStudentRoutes()
    {
        NavigationDefinitions.ForRole(UserRole.Student).Should().Equal(
            new NavigationItem("Find internships", AppRoutes.StudentInternships),
            new NavigationItem("Applications", AppRoutes.StudentApplications),
            new NavigationItem("CV feedback", AppRoutes.StudentCvFeedback),
            new NavigationItem("Evaluation history", AppRoutes.StudentEvaluationHistory),
            new NavigationItem("Profile", AppRoutes.StudentProfile));
    }

    [Fact]
    public void Given_RecruiterRole_When_GettingNavigation_Then_ReturnsOfficialRecruiterRoutes()
    {
        NavigationDefinitions.ForRole(UserRole.Recruiter).Should().Equal(
            new NavigationItem("Internship postings", AppRoutes.RecruiterInternshipPostings),
            new NavigationItem("Application review", AppRoutes.RecruiterApplicationReview),
            new NavigationItem("Skill-gap insights", AppRoutes.RecruiterSkillGapInsights),
            new NavigationItem("Notifications", AppRoutes.RecruiterNotifications));
    }

    [Fact]
    public void Given_AdminRole_When_GettingNavigation_Then_ReturnsOfficialAdminRoutes()
    {
        NavigationDefinitions.ForRole(UserRole.Admin).Should().Equal(
            new NavigationItem("Skill-gap insights", AppRoutes.AdminSkillGapInsights),
            new NavigationItem("Support sessions", AppRoutes.AdminSupportSessions),
            new NavigationItem("Students", AppRoutes.AdminStudents));
    }

    [Fact]
    public void Given_NoRole_When_GettingNavigation_Then_ReturnsNoItems()
    {
        NavigationDefinitions.ForRole(null).Should().BeEmpty();
    }
}
