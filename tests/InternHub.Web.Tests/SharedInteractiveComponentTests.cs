using Bunit;
using FluentAssertions;
using InternHub.Web.Shared.Components;
using InternHub.Web.Shell.Authentication;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

namespace InternHub.Web.Tests;

public sealed class SharedInteractiveComponentTests
{
    [Fact]
    public async Task GivenConfirmDialog_WhenConfirmedOrCancelled_ThenInvokesCallbacksAndCloses()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        var confirmed = 0;
        var cancelled = 0;
        var openChanges = new List<bool>();
        var component = context.Render<ConfirmDialog>(parameters => parameters
            .Add(parameter => parameter.IsOpen, true)
            .Add(parameter => parameter.Title, "Delete offer?")
            .Add(parameter => parameter.ConfirmLabel, "Delete")
            .Add(parameter => parameter.CancelLabel, "Keep")
            .Add(parameter => parameter.OnConfirm, () => confirmed++)
            .Add(parameter => parameter.OnCancel, () => cancelled++)
            .Add(parameter => parameter.IsOpenChanged, open => openChanges.Add(open))
            .AddChildContent("This action cannot be undone."));

        component.Find("[role='dialog']").GetAttribute("aria-modal").Should().Be("true");
        component.Find("h2").GetAttribute("id")
            .Should().Be(component.Find("[role='dialog']").GetAttribute("aria-labelledby"));
        component.FindAll("button").Select(button => button.TextContent.Trim())
            .Should().Equal("Keep", "Delete");

        await component.Find("button.confirm-dialog__button--confirm").ClickAsync();

        confirmed.Should().Be(1);
        cancelled.Should().Be(0);
        openChanges.Should().Equal(false);
        component.FindAll("[role='dialog']").Should().BeEmpty();
    }

    [Fact]
    public async Task GivenConfirmDialogPending_WhenConfirmCallbackIsRunning_ThenDisablesBothActions()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        var callbackCompletion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var component = context.Render<ConfirmDialog>(parameters => parameters
            .Add(parameter => parameter.IsOpen, true)
            .Add(parameter => parameter.Title, "Confirm changes")
            .Add(parameter => parameter.PendingLabel, "Saving...")
            .Add(parameter => parameter.OnConfirm, () => callbackCompletion.Task));

        var clickTask = component.Find("button.confirm-dialog__button--confirm").ClickAsync();
        component.WaitForAssertion(() =>
        {
            component.FindAll("button:disabled").Should().HaveCount(2);
            component.Find("button.confirm-dialog__button--confirm").TextContent.Should().Be("Saving...");
            component.Find("button.confirm-dialog__button--confirm").GetAttribute("aria-busy")
                .Should().Be("true");
        });

        callbackCompletion.SetResult();
        await clickTask;
        component.FindAll("[role='dialog']").Should().BeEmpty();
    }

    [Fact]
    public async Task GivenConfirmDialog_WhenEscapePressed_ThenCancelsAndRestoresFocusThroughJsModule()
    {
        using var context = new BunitContext();
        var module = context.JSInterop.SetupModule("./js/confirm-dialog.js");
        module.SetupVoid("activate", _ => true).SetVoidResult();
        module.SetupVoid("deactivate").SetVoidResult();
        var cancelled = 0;
        var component = context.Render<ConfirmDialog>(parameters => parameters
            .Add(parameter => parameter.IsOpen, true)
            .Add(parameter => parameter.Title, "Leave page?")
            .Add(parameter => parameter.OnCancel, () => cancelled++));

        await component.Find("[role='dialog']").TriggerEventAsync(
            "onkeydown",
            new KeyboardEventArgs { Key = "Escape" });

        cancelled.Should().Be(1);
        component.FindAll("[role='dialog']").Should().BeEmpty();
        module.Invocations.Should().Contain(invocation => invocation.Identifier == "activate");
        component.WaitForAssertion(() =>
            module.Invocations.Should().Contain(invocation => invocation.Identifier == "deactivate"));
    }

    [Fact]
    public async Task GivenConfirmDialog_WhenCancelSelected_ThenInvokesCancelAndCloseCallbacks()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        var cancelled = 0;
        var component = context.Render<ConfirmDialog>(parameters => parameters
            .Add(parameter => parameter.IsOpen, true)
            .Add(parameter => parameter.Title, "Discard changes?")
            .Add(parameter => parameter.OnCancel, () => cancelled++));

        await component.Find(".confirm-dialog__button--cancel").ClickAsync();

        cancelled.Should().Be(1);
        component.FindAll("[role='dialog']").Should().BeEmpty();
    }

    [Fact]
    public void GivenToastServiceMessages_WhenToastHostRenders_ThenShowsSeverityAndCanDismiss()
    {
        using var context = new BunitContext();
        var toastService = new ToastService();
        context.Services.AddSingleton(toastService);
        var host = context.Render<ToastHost>();
        var id = toastService.Error("Unable to save.");
        toastService.Success("Saved successfully.");

        host.WaitForAssertion(() =>
        {
            var alerts = host.FindAll(".toast");
            alerts.Should().HaveCount(2);
            alerts[0].GetAttribute("role").Should().Be("alert");
            alerts[0].GetAttribute("aria-live").Should().Be("assertive");
            alerts[0].TextContent.Should().Contain("Unable to save.");
            alerts[1].GetAttribute("role").Should().Be("status");
            alerts[1].GetAttribute("aria-live").Should().Be("polite");
            alerts[1].TextContent.Should().Contain("Saved successfully.");
        });

        host.FindAll(".toast__dismiss")[0].Click();
        host.FindAll(".toast").Should().ContainSingle();
        toastService.Messages.Should().ContainSingle().Which.Id.Should().NotBe(id);
    }

    [Theory]
    [InlineData(AlertVariant.Info, "polite", "status")]
    [InlineData(AlertVariant.Warning, "polite", "status")]
    [InlineData(AlertVariant.Error, "assertive", "alert")]
    public void GivenToastSeverity_WhenRendered_ThenUsesAccessibleSeverity(
        AlertVariant variant,
        string live,
        string role)
    {
        using var context = new BunitContext();

        var component = context.Render<Toast>(parameters => parameters
            .Add(parameter => parameter.Message, "Notice")
            .Add(parameter => parameter.Variant, variant));

        component.Find(".toast").GetAttribute("aria-live").Should().Be(live);
        component.Find(".toast").GetAttribute("role").Should().Be(role);
        component.Find(".toast").ClassList.Should().Contain($"toast--{variant.ToString().ToLowerInvariant()}");
    }

    [Fact]
    public void GivenToastServiceSeverityMethods_WhenCalled_ThenStoresOnlyProvidedMessages()
    {
        var service = new ToastService();
        var changed = 0;
        service.Changed += (_, _) => changed++;

        service.Success("Success message");
        service.Info("Info message");
        service.Warning("Warning message");
        service.Error("Error message");

        service.Messages.Select(message => message.Message)
            .Should().Equal("Success message", "Info message", "Warning message", "Error message");
        service.Messages.Select(message => message.Variant)
            .Should().Equal(
                AlertVariant.Success,
                AlertVariant.Info,
                AlertVariant.Warning,
                AlertVariant.Error);
        changed.Should().Be(4);
    }

    [Fact]
    public void GivenAnalysisProgress_WhenRenderedAndCancelled_ThenAnnouncesBusyStateAndInvokesCallback()
    {
        using var context = new BunitContext();
        var cancelled = 0;
        var component = context.Render<AnalysisProgress>(parameters => parameters
            .Add(parameter => parameter.Message, "Reviewing your CV.")
            .Add(parameter => parameter.OnCancel, () => cancelled++));

        var status = component.Find("[role='status']");
        status.GetAttribute("aria-busy").Should().Be("true");
        status.GetAttribute("aria-live").Should().Be("polite");
        status.TextContent.Should().Contain("Reviewing your CV.");
        status.TextContent.Should().NotContain("%");
        component.Find("button").Click();

        cancelled.Should().Be(1);
    }

    [Theory]
    [InlineData(2, 10, 8, 4, "Seats available", "available", "8")]
    [InlineData(8, 10, 2, 3, "Few seats available", "few", "2")]
    [InlineData(10, 10, 0, 3, "Full", "full", "0")]
    [InlineData(0, 0, 0, 2, "Full", "full", "0")]
    [InlineData(12, 10, 0, 2, "Full", "full", "0")]
    public void GivenRecruiterSeatValues_WhenRendered_ThenShowsCallerCountsAndSemanticProgress(
        int accepted,
        int maxSeats,
        int remaining,
        int threshold,
        string expectedStatus,
        string expectedClass,
        string expectedRemaining)
    {
        using var context = CreateAuthenticatedContext(UserRole.Recruiter);

        var component = context.Render<SeatProgress>(parameters => parameters
            .Add(parameter => parameter.Accepted, accepted)
            .Add(parameter => parameter.MaxSeats, maxSeats)
            .Add(parameter => parameter.Remaining, remaining)
            .Add(parameter => parameter.FewSeatsThreshold, threshold));

        component.Find(".seat-progress__status").TextContent.Should().Be(expectedStatus);
        component.Find(".seat-progress__counts").TextContent.Should()
            .Contain($"{accepted} of {maxSeats}").And.Contain($"{expectedRemaining} seats remaining");
        component.Find("[role='progressbar']").GetAttribute("aria-valuetext").Should()
            .Contain($"{accepted} of {maxSeats} accepted");
        component.Find($".seat-progress__fill--{expectedClass}").Should().NotBeNull();
    }

    [Theory]
    [InlineData(UserRole.Student)]
    [InlineData(UserRole.Admin)]
    public void GivenNonRecruiter_WhenSeatProgressRenders_ThenDoesNotExposeRecruiterInformation(
        UserRole role)
    {
        using var context = CreateAuthenticatedContext(role);

        var component = context.Render<SeatProgress>(parameters => parameters
            .Add(parameter => parameter.Accepted, 2)
            .Add(parameter => parameter.MaxSeats, 10)
            .Add(parameter => parameter.Remaining, 8)
            .Add(parameter => parameter.FewSeatsThreshold, 3));

        component.Markup.Should().BeEmpty();
    }

    [Theory]
    [InlineData(SupportSessionStatus.Active, "Support session active")]
    [InlineData(SupportSessionStatus.Reconnecting, "Reconnecting to support session")]
    [InlineData(SupportSessionStatus.Inactive, "Support session inactive")]
    public void GivenSupportSessionState_WhenBannerRenders_ThenShowsOnlyProvidedSessionDetails(
        SupportSessionStatus state,
        string expectedState)
    {
        using var context = new BunitContext();

        var component = context.Render<SupportSessionBanner>(parameters => parameters
            .Add(parameter => parameter.Status, state)
            .Add(parameter => parameter.StudentName, "Student Example")
            .Add(parameter => parameter.ExpiryText, "Expires at 15:30"));

        component.Find("[aria-live='polite']").TextContent.Should().Contain(expectedState)
            .And.Contain("Student Example")
            .And.Contain("Expires at 15:30");
        component.FindAll("button").Should().BeEmpty();
    }

    [Fact]
    public void GivenActiveSupportBanner_WhenEnded_ThenInvokesOwnerCallback()
    {
        using var context = new BunitContext();
        var endCount = 0;
        var component = context.Render<SupportSessionBanner>(parameters => parameters
            .Add(parameter => parameter.Status, SupportSessionStatus.Active)
            .Add(parameter => parameter.StudentName, "Real student")
            .Add(parameter => parameter.OnEnd, () => endCount++));

        component.Find("button").Click();

        endCount.Should().Be(1);
    }

    private static BunitContext CreateAuthenticatedContext(UserRole role)
    {
        var context = new BunitContext();
        context.Services.AddSingleton<ICurrentUserContext>(
            new FixedUserContext(new CurrentUserState(true, "User", role)));
        return context;
    }

    private sealed class FixedUserContext(CurrentUserState currentUser) : ICurrentUserContext
    {
        public CurrentUserState CurrentUser { get; } = currentUser;

        public event EventHandler? CurrentUserChanged
        {
            add { }
            remove { }
        }
    }
}
