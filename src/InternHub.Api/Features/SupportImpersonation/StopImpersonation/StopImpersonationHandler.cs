using InternHub.Api.Features.Shared;
using InternHub.Api.Features.SupportImpersonation.Domain;
using InternHub.Api.Features.SupportImpersonation.GetImpersonationSession;
using InternHub.Api.Features.SupportImpersonation.Security;
using Microsoft.Extensions.Logging;

namespace InternHub.Api.Features.SupportImpersonation.StopImpersonation;

public sealed class StopImpersonationHandler(
    ImpersonationSessionValidator validator,
    IImpersonationSessionStore sessionStore,
    IImpersonationAuditStore auditStore,
    TimeProvider timeProvider,
    ILogger<StopImpersonationHandler> logger) : IStopImpersonationHandler
{
    public async Task<Result<ImpersonationSessionStatusResponse>> HandleStopAsync(
        StopImpersonationCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        cancellationToken.ThrowIfCancellationRequested();

        var actorResult = await validator.ValidateAdminActorAsync(
            command.User,
            command.SpoofedHeaderName,
            ImpersonationAuditActions.SessionStop,
            Guid.Empty,
            cancellationToken);

        if (actorResult.Status != ResultStatus.Success)
        {
            return MapActorFailure(actorResult);
        }

        var sessionResult = await validator.ValidateOwnedSessionAsync(
            actorResult.Value,
            command.OpaqueSessionId,
            requireActive: false,
            ImpersonationAuditActions.SessionStop,
            cancellationToken);

        if (sessionResult.Status != ResultStatus.Success)
        {
            return MapSessionFailure(sessionResult);
        }

        var session = sessionResult.Value!;
        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;

        ImpersonationSessionTransitionResult transition;
        try
        {
            transition = await sessionStore.TryTransitionWithAuditAsync(
                session.OpaqueSessionId,
                ImpersonationSessionTransitionKind.Stop,
                nowUtc,
                revocationReason: null,
                cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogError(
                exception,
                "Failed to atomically stop support impersonation session {SessionId} for actor {ActorId} and subject {SubjectId}.",
                session.Id,
                session.ActorId,
                session.SubjectId);

            return Result<ImpersonationSessionStatusResponse>.ServiceUnavailable(
                "Impersonation session could not be stopped because audit persistence failed.");
        }

        if (transition.Status == ImpersonationSessionTransitionStatus.NotFound)
        {
            return Result<ImpersonationSessionStatusResponse>.NotFound("Impersonation session was not found.");
        }

        var currentSession = transition.Session ?? session;

        if (transition.Status == ImpersonationSessionTransitionStatus.InvalidState)
        {
            await auditStore.AppendAsync(
                ImpersonationAuditRecord.Create(
                    currentSession.ActorId,
                    currentSession.SubjectId,
                    currentSession.Id,
                    ImpersonationAuditActions.SessionStop,
                    $"Impersonation session cannot be stopped from status '{currentSession.Status}'.",
                    ImpersonationAuditOutcome.Denied,
                    nowUtc),
                cancellationToken);

            return Result<ImpersonationSessionStatusResponse>.Conflict(
                $"Impersonation session cannot be stopped because its current status is '{currentSession.Status}'.");
        }

        logger.LogInformation(
            "Support impersonation session {SessionId} stopped by actor {ActorId} for subject {SubjectId}.",
            currentSession.Id,
            currentSession.ActorId,
            currentSession.SubjectId);

        return Result<ImpersonationSessionStatusResponse>.Success(
            GetImpersonationSessionHandler.MapResponse(currentSession));
    }

    public async Task<Result<ImpersonationSessionStatusResponse>> HandleRevokeAsync(
        RevokeImpersonationCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        cancellationToken.ThrowIfCancellationRequested();

        var actorResult = await validator.ValidateAdminActorAsync(
            command.User,
            command.SpoofedHeaderName,
            ImpersonationAuditActions.SessionRevoke,
            Guid.Empty,
            cancellationToken);

        if (actorResult.Status != ResultStatus.Success)
        {
            return MapActorFailure(actorResult);
        }

        var sessionResult = await validator.ValidateOwnedSessionAsync(
            actorResult.Value,
            command.OpaqueSessionId,
            requireActive: false,
            ImpersonationAuditActions.SessionRevoke,
            cancellationToken);

        if (sessionResult.Status != ResultStatus.Success)
        {
            return MapSessionFailure(sessionResult);
        }

        var session = sessionResult.Value!;
        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;

        ImpersonationSessionTransitionResult transition;
        try
        {
            transition = await sessionStore.TryTransitionWithAuditAsync(
                session.OpaqueSessionId,
                ImpersonationSessionTransitionKind.Revoke,
                nowUtc,
                command.Reason,
                cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogError(
                exception,
                "Failed to atomically revoke support impersonation session {SessionId} for actor {ActorId} and subject {SubjectId}.",
                session.Id,
                session.ActorId,
                session.SubjectId);

            return Result<ImpersonationSessionStatusResponse>.ServiceUnavailable(
                "Impersonation session could not be revoked because audit persistence failed.");
        }

        if (transition.Status == ImpersonationSessionTransitionStatus.NotFound)
        {
            return Result<ImpersonationSessionStatusResponse>.NotFound("Impersonation session was not found.");
        }

        var currentSession = transition.Session ?? session;

        if (transition.Status == ImpersonationSessionTransitionStatus.InvalidState)
        {
            await auditStore.AppendAsync(
                ImpersonationAuditRecord.Create(
                    currentSession.ActorId,
                    currentSession.SubjectId,
                    currentSession.Id,
                    ImpersonationAuditActions.SessionRevoke,
                    $"Impersonation session cannot be revoked from status '{currentSession.Status}'.",
                    ImpersonationAuditOutcome.Denied,
                    nowUtc),
                cancellationToken);

            return Result<ImpersonationSessionStatusResponse>.Conflict(
                $"Impersonation session cannot be revoked because its current status is '{currentSession.Status}'.");
        }

        logger.LogInformation(
            "Support impersonation session {SessionId} revoked by actor {ActorId} for subject {SubjectId}.",
            currentSession.Id,
            currentSession.ActorId,
            currentSession.SubjectId);

        return Result<ImpersonationSessionStatusResponse>.Success(
            GetImpersonationSessionHandler.MapResponse(currentSession));
    }

    private static Result<ImpersonationSessionStatusResponse> MapActorFailure(Result<Guid> result) =>
        result.Status == ResultStatus.Unauthorized
            ? Result<ImpersonationSessionStatusResponse>.Unauthorized(result.Error!)
            : Result<ImpersonationSessionStatusResponse>.Forbidden(result.Error!);

    private static Result<ImpersonationSessionStatusResponse> MapSessionFailure(
        Result<ImpersonationSession> result) => result.Status switch
    {
        ResultStatus.Validation => Result<ImpersonationSessionStatusResponse>.Validation(result.Error!),
        ResultStatus.NotFound => Result<ImpersonationSessionStatusResponse>.NotFound(result.Error!),
        ResultStatus.Unauthorized => Result<ImpersonationSessionStatusResponse>.Unauthorized(result.Error!),
        ResultStatus.ServiceUnavailable => Result<ImpersonationSessionStatusResponse>.ServiceUnavailable(result.Error!),
        _ => Result<ImpersonationSessionStatusResponse>.Forbidden(result.Error!)
    };
}
