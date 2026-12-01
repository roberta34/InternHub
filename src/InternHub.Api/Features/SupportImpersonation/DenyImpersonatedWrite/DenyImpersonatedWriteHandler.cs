using System.Security.Claims;
using InternHub.Api.Features.Shared;
using InternHub.Api.Features.SupportImpersonation.Domain;
using InternHub.Api.Features.SupportImpersonation.Security;
using Microsoft.Extensions.Logging;

namespace InternHub.Api.Features.SupportImpersonation.DenyImpersonatedWrite;

public sealed record DenyImpersonatedWriteCommand(
    ClaimsPrincipal User,
    string OpaqueSessionId,
    SupportImpersonationOperation AttemptedOperation,
    string HttpMethod,
    string? SpoofedHeaderName = null);

public interface IDenyImpersonatedWriteHandler
{
    Task<Result<bool>> HandleAsync(
        DenyImpersonatedWriteCommand command,
        CancellationToken cancellationToken = default);
}

public sealed class DenyImpersonatedWriteHandler(
    ImpersonationSessionValidator validator,
    IImpersonationOperationAuthorizer operationAuthorizer,
    IImpersonationAuditStore auditStore,
    TimeProvider timeProvider,
    ILogger<DenyImpersonatedWriteHandler>? logger = null) : IDenyImpersonatedWriteHandler
{
    public async Task<Result<bool>> HandleAsync(
        DenyImpersonatedWriteCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        cancellationToken.ThrowIfCancellationRequested();

        var actorResult = await validator.ValidateAdminActorAsync(
            command.User,
            command.SpoofedHeaderName,
            ImpersonationAuditActions.WriteOperationDenied,
            Guid.Empty,
            cancellationToken);

        if (actorResult.Status != ResultStatus.Success)
        {
            return actorResult.Status == ResultStatus.Unauthorized
                ? Result<bool>.Unauthorized(actorResult.Error!)
                : Result<bool>.Forbidden(actorResult.Error!);
        }

        var sessionResult = await validator.ValidateOwnedSessionAsync(
            actorResult.Value,
            command.OpaqueSessionId,
            requireActive: true,
            ImpersonationAuditActions.WriteOperationDenied,
            cancellationToken);

        if (sessionResult.Status != ResultStatus.Success)
        {
            return sessionResult.Status switch
            {
                ResultStatus.Validation => Result<bool>.Validation(sessionResult.Error!),
                ResultStatus.NotFound => Result<bool>.NotFound(sessionResult.Error!),
                ResultStatus.Unauthorized => Result<bool>.Unauthorized(sessionResult.Error!),
                ResultStatus.ServiceUnavailable => Result<bool>.ServiceUnavailable(sessionResult.Error!),
                _ => Result<bool>.Forbidden(sessionResult.Error!)
            };
        }

        var session = sessionResult.Value!;
        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        var decision = operationAuthorizer.Authorize(command.AttemptedOperation, command.HttpMethod);

        var denialReason = decision.IsAllowed
            ? "Write operations are strictly forbidden during read-only support impersonation."
            : decision.Reason;

        try
        {
            await auditStore.AppendAsync(
                ImpersonationAuditRecord.Create(
                    session.ActorId,
                    session.SubjectId,
                    session.Id,
                    ImpersonationAuditActions.WriteOperationDenied,
                    denialReason,
                    ImpersonationAuditOutcome.Denied,
                    nowUtc),
                cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger?.LogError(
                exception,
                "Blocked support write operation for impersonation session {SessionId} and actor {ActorId}, but failed to persist the required audit record.",
                session.Id,
                session.ActorId);

            return Result<bool>.ServiceUnavailable(
                "Write operation was blocked during active impersonation, but the required audit record could not be persisted.");
        }

        return Result<bool>.Forbidden(denialReason);
    }
}
