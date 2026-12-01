using InternHub.Api.Features.Shared;
using InternHub.Api.Features.SupportImpersonation.Domain;
using InternHub.Api.Features.SupportImpersonation.Security;

namespace InternHub.Api.Features.SupportImpersonation.GetImpersonationSession;

public sealed class GetImpersonationSessionHandler(
    ImpersonationSessionValidator validator,
    IImpersonationSessionStore sessionStore,
    TimeProvider timeProvider) : IGetImpersonationSessionHandler
{
    public async Task<Result<ImpersonationSessionStatusResponse>> HandleCurrentAsync(
        GetCurrentImpersonationSessionQuery query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        cancellationToken.ThrowIfCancellationRequested();

        var actorResult = await validator.ValidateAdminActorAsync(
            query.User,
            query.SpoofedHeaderName,
            ImpersonationAuditActions.SessionStatus,
            Guid.Empty,
            cancellationToken);

        if (actorResult.Status != ResultStatus.Success)
        {
            return MapFailure(actorResult);
        }

        var actorId = actorResult.Value;
        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;

        var activeSession = await sessionStore.FindActiveByActorIdAsync(actorId, cancellationToken);
        if (activeSession is null)
        {
            return Result<ImpersonationSessionStatusResponse>.NotFound(
                "No active impersonation session exists for the authenticated administrator.");
        }

        var expiryResult = await validator.TransitionIfExpiredAsync(activeSession, nowUtc, cancellationToken);
        if (expiryResult.Status != ResultStatus.Success)
        {
            return MapSessionFailure(expiryResult);
        }

        activeSession = expiryResult.Value!;

        if (!activeSession.IsActiveAt(nowUtc))
        {
            return Result<ImpersonationSessionStatusResponse>.NotFound(
                "No active impersonation session exists for the authenticated administrator.");
        }

        return Result<ImpersonationSessionStatusResponse>.Success(MapResponse(activeSession));
    }

    public async Task<Result<ImpersonationSessionStatusResponse>> HandleByIdAsync(
        GetImpersonationSessionByIdQuery query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        cancellationToken.ThrowIfCancellationRequested();

        var actorResult = await validator.ValidateAdminActorAsync(
            query.User,
            query.SpoofedHeaderName,
            ImpersonationAuditActions.SessionStatus,
            Guid.Empty,
            cancellationToken);

        if (actorResult.Status != ResultStatus.Success)
        {
            return MapFailure(actorResult);
        }

        var sessionResult = await validator.ValidateOwnedSessionAsync(
            actorResult.Value,
            query.OpaqueSessionId,
            requireActive: false,
            ImpersonationAuditActions.SessionStatus,
            cancellationToken);

        if (sessionResult.Status != ResultStatus.Success)
        {
            return MapSessionFailure(sessionResult);
        }

        return Result<ImpersonationSessionStatusResponse>.Success(MapResponse(sessionResult.Value!));
    }

    internal static ImpersonationSessionStatusResponse MapResponse(ImpersonationSession session) =>
        new(
            session.Id,
            session.OpaqueSessionId,
            session.ActorId,
            session.SubjectId,
            session.Reason,
            session.CreatedAtUtc,
            session.ExpiresAtUtc,
            session.EndedAtUtc,
            session.Status,
            session.RevocationReason,
            IsReadOnly: true);

    private static Result<ImpersonationSessionStatusResponse> MapFailure(Result<Guid> result) =>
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
