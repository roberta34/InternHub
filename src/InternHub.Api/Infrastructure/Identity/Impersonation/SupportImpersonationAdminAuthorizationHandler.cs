using InternHub.Api.Features.SupportImpersonation.Domain;
using InternHub.Api.Features.SupportImpersonation.Security;
using Microsoft.AspNetCore.Authorization;

namespace InternHub.Api.Infrastructure.Identity.Impersonation;

public sealed class SupportImpersonationAdminRequirement : IAuthorizationRequirement;

public sealed class SupportImpersonationAdminAuthorizationHandler(
    IImpersonationActorGuard actorGuard,
    IImpersonationAuditStore auditStore,
    TimeProvider timeProvider)
    : AuthorizationHandler<SupportImpersonationAdminRequirement>
{
    protected override async Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        SupportImpersonationAdminRequirement requirement)
    {
        var resolution = actorGuard.ResolveAuthenticatedAdmin(context.User);

        if (resolution.Status == ImpersonationActorStatus.Authorized)
        {
            context.Succeed(requirement);
            return;
        }

        if (resolution.Status == ImpersonationActorStatus.Unauthorized)
        {
            return;
        }

        await auditStore.AppendAsync(
            ImpersonationAuditRecord.Create(
                resolution.ObservedCallerId ?? Guid.Empty,
                Guid.Empty,
                impersonationSessionId: null,
                ImpersonationAuditActions.AuthorizationDenied,
                resolution.Error ?? "Support impersonation requires administrator authorization.",
                ImpersonationAuditOutcome.Denied,
                timeProvider.GetUtcNow().UtcDateTime));

        context.Fail(new AuthorizationFailureReason(
            this,
            resolution.Error ?? "Support impersonation requires administrator authorization."));
    }
}
