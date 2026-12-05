using System.Net;
using Bunit;
using FluentAssertions;
using InternHub.Web.Pages;
using InternHub.Web.Shell.Api;
using InternHub.Web.Shell.Authentication;
using InternHub.Web.Shell.Layout;
using InternHub.Web.Shell.Navigation;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace InternHub.Web.Tests;

public class AuthenticationPagesTests
{
    [Theory]
    [InlineData(UserRole.Student, "/offers")]
    [InlineData(UserRole.Recruiter, "/recruiter/postings")]
    [InlineData(UserRole.Admin, "/insights")]
    public void GivenSuccessfulSignIn_WhenSubmitting_ThenNavigatesToRoleLanding(
        UserRole role,
        string destination)
    {
        var session = new StubAuthSessionService
        {
            Login = (_, _) => Task.FromResult(ApiResult<CurrentUserState>.Success(
                new CurrentUserState(true, "Demo user", role)))
        };
        using var context = CreateContext(session);
        var component = context.Render<SignIn>();
        FillSignInForm(component);

        component.Find("form").Submit();

        context.Services.GetRequiredService<NavigationManager>().Uri.Should().Be(
            $"http://localhost{destination}");
        session.LastLoginRequest!.Email.Should().Be("student01@demo.test");
    }

    [Fact]
    public void GivenSafeReturnUrl_WhenSignInSucceeds_ThenNavigatesToThatLocalUrl()
    {
        var session = new StubAuthSessionService
        {
            Login = (_, _) => Task.FromResult(ApiResult<CurrentUserState>.Success(
                new CurrentUserState(true, "Demo student", UserRole.Student)))
        };
        using var context = CreateContext(session);
        var navigationManager = context.Services.GetRequiredService<NavigationManager>();
        navigationManager.NavigateTo(
            navigationManager.GetUriWithQueryParameter("returnUrl", "/applications?page=2"));
        var component = context.Render<SignIn>();
        FillSignInForm(component);

        component.Find("form").Submit();

        context.Services.GetRequiredService<NavigationManager>().Uri.Should().Be(
            "http://localhost/applications?page=2");
    }

    [Fact]
    public void GivenOpenRedirectReturnUrl_WhenSignInSucceeds_ThenUsesRoleLanding()
    {
        var session = new StubAuthSessionService
        {
            Login = (_, _) => Task.FromResult(ApiResult<CurrentUserState>.Success(
                new CurrentUserState(true, "Demo student", UserRole.Student)))
        };
        using var context = CreateContext(session);
        var navigationManager = context.Services.GetRequiredService<NavigationManager>();
        navigationManager.NavigateTo(
            navigationManager.GetUriWithQueryParameter("returnUrl", "//attacker.test"));
        var component = context.Render<SignIn>();
        FillSignInForm(component);

        component.Find("form").Submit();

        context.Services.GetRequiredService<NavigationManager>().Uri.Should().Be(
            "http://localhost/offers");
    }

    [Fact]
    public void GivenInvalidCredentials_WhenSignInFails_ThenShowsInlineErrorWithoutNavigating()
    {
        var session = new StubAuthSessionService();
        using var context = CreateContext(session);
        var component = context.Render<SignIn>();
        FillSignInForm(component);

        component.Find("form").Submit();

        component.Find("[role='alert']").TextContent.Should().Contain("email or password");
        context.Services.GetRequiredService<NavigationManager>().Uri.Should().Be("http://localhost/");
        session.LastLoginRequest!.Password.Should().Be("synthetic-password");
    }

    [Fact]
    public void GivenInvalidSignInForm_WhenSubmitted_ThenShowsInlineValidationAndDoesNotCallService()
    {
        var session = new StubAuthSessionService();
        using var context = CreateContext(session);
        var component = context.Render<SignIn>();

        component.Find("form").Submit();

        component.Find("#sign-in-email-errors").TextContent.Should().Contain("email address");
        component.Find("#sign-in-password-errors").TextContent.Should().Contain("password");
        session.LoginCount.Should().Be(0);
    }

    [Fact]
    public async Task GivenPendingSignIn_WhenSubmitted_ThenDisablesSubmitUntilComplete()
    {
        var pendingLogin = new TaskCompletionSource<ApiResult<CurrentUserState>>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var session = new StubAuthSessionService
        {
            Login = (_, _) => pendingLogin.Task
        };
        using var context = CreateContext(session);
        var component = context.Render<SignIn>();
        FillSignInForm(component);

        var submitTask = component.Find("form").SubmitAsync();

        component.Find("button[type='submit']").HasAttribute("disabled").Should().BeTrue();
        component.Find("[role='status']").TextContent.Should().Contain("Checking your account");
        pendingLogin.SetResult(ApiResult<CurrentUserState>.Failure(
            new ApiError(ApiErrorType.Unauthorized, "Invalid")));
        await submitTask;
        component.Find("button[type='submit']").HasAttribute("disabled").Should().BeFalse();
    }

    [Fact]
    public void GivenRegistrationReturns201_WhenSubmitted_ThenNavigatesToSignInWithoutLogin()
    {
        var session = new StubAuthSessionService();
        using var context = CreateContext(session);
        var component = context.Render<Register>();
        FillRegisterForm(component);

        component.Find("form").Submit();

        context.Services.GetRequiredService<NavigationManager>().Uri.Should().Be(
            "http://localhost/sign-in?registered=true");
        session.RegisterCount.Should().Be(1);
        session.LoginCount.Should().Be(0);
        session.LastRegisterRequest!.FullName.Should().Be("Demo Student");
    }

    [Fact]
    public void GivenInvalidRegistration_WhenSubmitted_ThenShowsRequiredValidationWithoutPosting()
    {
        var session = new StubAuthSessionService();
        using var context = CreateContext(session);
        var component = context.Render<Register>();

        component.Find("form").Submit();

        component.Find("#register-name-errors").TextContent.Should().Contain("full name");
        component.Find("#register-email-errors").TextContent.Should().Contain("email address");
        component.Find("#register-password-errors").TextContent.Should().Contain("password");
        session.RegisterCount.Should().Be(0);
    }

    [Theory]
    [InlineData(ApiErrorType.Validation, "Check the details")]
    [InlineData(ApiErrorType.Conflict, "already exists")]
    [InlineData(ApiErrorType.Network, "details are still here")]
    public void GivenRegistrationError_WhenSubmitted_ThenShowsErrorAndPreservesFields(
        ApiErrorType errorType,
        string expectedMessage)
    {
        var session = new StubAuthSessionService
        {
            Register = (_, _) => Task.FromResult(ApiResult<RegisterStudentResponse>.Failure(
                new ApiError(errorType, "server details", errorType == ApiErrorType.Conflict
                    ? HttpStatusCode.Conflict
                    : null)))
        };
        using var context = CreateContext(session);
        var component = context.Render<Register>();
        FillRegisterForm(component);

        component.Find("form").Submit();

        component.Find("[role='alert']").TextContent.Should().Contain(expectedMessage);
        component.Find("#register-name").GetAttribute("value").Should().Be("Demo Student");
        component.Find("#register-email").GetAttribute("value").Should().Be("student01@demo.test");
        component.Find("#register-password").GetAttribute("value").Should().Be("synthetic-password");
        context.Services.GetRequiredService<NavigationManager>().Uri.Should().Be("http://localhost/");
    }

    [Fact]
    public void GivenAuthenticatedUser_WhenSigningOut_ThenClearsSessionAndNavigatesToSignIn()
    {
        using var context = new BunitContext();
        var session = new StubAuthSessionService();
        context.Services.AddSingleton<IAuthSessionService>(session);
        context.Services.AddSingleton<ICurrentUserContext>(
            new MutableCurrentUserContext(new CurrentUserState(true, "Demo user", UserRole.Student)));
        var component = context.Render<UserMenu>();

        component.Find(".user-menu__sign-out").Click();

        session.LogoutCount.Should().Be(1);
        context.Services.GetRequiredService<NavigationManager>().Uri.Should().Be(
            "http://localhost/sign-in");
    }

    private static BunitContext CreateContext(StubAuthSessionService session)
    {
        var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        context.Services.AddSingleton<IAuthSessionService>(session);
        return context;
    }

    private static void FillSignInForm(IRenderedComponent<SignIn> component)
    {
        component.Find("#sign-in-email").Change("student01@demo.test");
        component.Find("#sign-in-password").Change("synthetic-password");
    }

    private static void FillRegisterForm(IRenderedComponent<Register> component)
    {
        component.Find("#register-name").Change("Demo Student");
        component.Find("#register-email").Change("student01@demo.test");
        component.Find("#register-password").Change("synthetic-password");
    }
}
