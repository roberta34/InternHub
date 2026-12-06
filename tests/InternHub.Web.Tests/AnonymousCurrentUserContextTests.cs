using FluentAssertions;
using InternHub.Web.Shell.Authentication;

namespace InternHub.Web.Tests;

public class AnonymousCurrentUserContextTests
{
    [Fact]
    public void Given_DefaultContext_When_ReadingCurrentUser_Then_UserIsAnonymous()
    {
        var context = new AnonymousCurrentUserContext();

        context.CurrentUser.Should().Be(CurrentUserState.Anonymous);
        context.CurrentUser.IsAuthenticated.Should().BeFalse();
        context.CurrentUser.DisplayName.Should().BeNull();
        context.CurrentUser.Role.Should().BeNull();
    }
}
