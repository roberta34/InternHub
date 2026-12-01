using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using InternHub.Api.Features.Shared;
using InternHub.Api.Features.SupportImpersonation.Domain;
using Microsoft.Extensions.Logging;

namespace InternHub.Api.Features.SupportImpersonation.Security;

public sealed class ImpersonationSessionValidator(
    IImpersonationActorGuard actorGuard,
    IImpersonationSessionStore sessionStore,
    IImpersonationAuditStore auditStore,
    TimeProvider timeProvider,
    ILogger<ImpersonationSessionValidator>? logger = null)
{
    public async Task<Result<Guid>> ValidateAdminActorAsync(
        ClaimsPrincipal? principal,
        string? spoofedHeaderName,
        string auditAction,
        Guid subjectId,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;

        var actor = actorGuard.ResolveAuthenticatedAdmin(principal);
        if (actor.Status == ImpersonationActorStatus.Unauthorized)
        {
            return Result<Guid>.Unauthorized(actor.Error ?? "Authentication is required.");
        }

        if (actor.Status is ImpersonationActorStatus.Forbidden or ImpersonationActorStatus.NestedImpersonation
            || actor.ActorId is null)
        {
            await auditStore.AppendAsync(
                ImpersonationAuditRecord.Create(
                    actor.ObservedCallerId ?? Guid.Empty,
                    subjectId,
                    impersonationSessionId: null,
                    auditAction,
                    actor.Error ?? "Administrator authorization is required.",
                    ImpersonationAuditOutcome.Denied,
                    nowUtc),
                cancellationToken);

            return Result<Guid>.Forbidden(actor.Error ?? "Administrator authorization is required.");
        }

        if (!string.IsNullOrWhiteSpace(spoofedHeaderName))
        {
            await auditStore.AppendAsync(
                ImpersonationAuditRecord.Create(
                    actor.ActorId.Value,
                    subjectId,
                    impersonationSessionId: null,
                    ImpersonationAuditActions.HeaderSpoofingDenied,
                    $"Untrusted identity header '{spoofedHeaderName}' is forbidden.",
                    ImpersonationAuditOutcome.Denied,
                    nowUtc),
                cancellationToken);

            return Result<Guid>.Forbidden(
                "Client-supplied identity or impersonation headers are forbidden.");
        }

        return Result<Guid>.Success(actor.ActorId.Value);
    }

    public async Task<Result<ImpersonationSession>> ValidateOwnedSessionAsync(
        Guid actorId,
        string? opaqueSessionId,
        bool requireActive,
        string auditAction,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;

        if (string.IsNullOrWhiteSpace(opaqueSessionId))
        {
            await auditStore.AppendAsync(
                ImpersonationAuditRecord.Create(
                    actorId,
                    Guid.Empty,
                    impersonationSessionId: null,
                    auditAction,
                    "Impersonation session identifier is missing.",
                    ImpersonationAuditOutcome.Denied,
                    nowUtc),
                cancellationToken);

            return Result<ImpersonationSession>.Validation("Impersonation session identifier is required.");
        }

        var trimmedOpaqueId = opaqueSessionId.Trim();
        var session = await sessionStore.FindByOpaqueIdAsync(trimmedOpaqueId, cancellationToken);

        if (session is null || !FixedTimeEquals(session.OpaqueSessionId, trimmedOpaqueId))
        {
            await auditStore.AppendAsync(
                ImpersonationAuditRecord.Create(
                    actorId,
                    Guid.Empty,
                    impersonationSessionId: null,
                    auditAction,
                    "Impersonation session was not found.",
                    ImpersonationAuditOutcome.Denied,
                    nowUtc),
                cancellationToken);

            return Result<ImpersonationSession>.NotFound("Impersonation session was not found.");
        }

        if (session.ActorId != actorId)
        {
            await auditStore.AppendAsync(
                ImpersonationAuditRecord.Create(
                    actorId,
                    session.SubjectId,
                    session.Id,
                    auditAction,
                    "Cross-actor impersonation session access is forbidden.",
                    ImpersonationAuditOutcome.Denied,
                    nowUtc),
                cancellationToken);

            return Result<ImpersonationSession>.Forbidden(
                "You are not authorized to access another actor's impersonation session.");
        }

        var expiryResult = await TransitionIfExpiredAsync(session, nowUtc, cancellationToken);
        if (expiryResult.Status != ResultStatus.Success)
        {
            return expiryResult;
        }

        session = expiryResult.Value!;

        if (!requireActive)
        {
            return Result<ImpersonationSession>.Success(session);
        }

        if (session.Status == ImpersonationSessionStatus.Expired)
        {
            await auditStore.AppendAsync(
                ImpersonationAuditRecord.Create(
                    actorId,
                    session.SubjectId,
                    session.Id,
                    auditAction,
                    "Impersonation session has expired.",
                    ImpersonationAuditOutcome.Denied,
                    nowUtc),
                cancellationToken);

            return Result<ImpersonationSession>.Forbidden("Impersonation session has expired.");
        }

        if (session.Status == ImpersonationSessionStatus.Revoked)
        {
            await auditStore.AppendAsync(
                ImpersonationAuditRecord.Create(
                    actorId,
                    session.SubjectId,
                    session.Id,
                    auditAction,
                    "Impersonation session has been revoked.",
                    ImpersonationAuditOutcome.Denied,
                    nowUtc),
                cancellationToken);

            return Result<ImpersonationSession>.Forbidden("Impersonation session has been revoked.");
        }

        if (session.Status == ImpersonationSessionStatus.Stopped)
        {
            await auditStore.AppendAsync(
                ImpersonationAuditRecord.Create(
                    actorId,
                    session.SubjectId,
                    session.Id,
                    auditAction,
                    "Impersonation session has already been stopped.",
                    ImpersonationAuditOutcome.Denied,
                    nowUtc),
                cancellationToken);

            return Result<ImpersonationSession>.Forbidden("Impersonation session has been stopped.");
        }

        return Result<ImpersonationSession>.Success(session);
    }

    public async Task<Result<ImpersonationSession>> TransitionIfExpiredAsync(
        ImpersonationSession session,
        DateTime nowUtc,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(session);
        cancellationToken.ThrowIfCancellationRequested();

        if (session.Status != ImpersonationSessionStatus.Active || !session.IsExpired(nowUtc))
        {
            return Result<ImpersonationSession>.Success(session);
        }

        try
        {
            var transition = await sessionStore.TryTransitionWithAuditAsync(
                session.OpaqueSessionId,
                ImpersonationSessionTransitionKind.Expire,
                nowUtc,
                revocationReason: null,
                cancellationToken);

            if (transition.Status == ImpersonationSessionTransitionStatus.NotFound)
            {
                return Result<ImpersonationSession>.NotFound("Impersonation session was not found.");
            }

            return Result<ImpersonationSession>.Success(transition.Session ?? session);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger?.LogError(
                exception,
                "Failed to atomically expire support impersonation session {SessionId} for actor {ActorId} and subject {SubjectId}.",
                session.Id,
                session.ActorId,
                session.SubjectId);

            return Result<ImpersonationSession>.ServiceUnavailable(
                "Impersonation session expiration could not be persisted with its required audit record.");
        }
    }

    private static bool FixedTimeEquals(string expected, string actual)
    {
        var expectedBytes = Encoding.UTF8.GetBytes(expected);
        var actualBytes = Encoding.UTF8.GetBytes(actual);

        if (expectedBytes.Length != actualBytes.Length)
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(expectedBytes, actualBytes);
    }
}
