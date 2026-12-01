using InternHub.Api.Features.Shared;
using InternHub.Api.Features.SupportImpersonation.Domain;
using InternHub.Api.Features.SupportImpersonation.Security;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace InternHub.Api.Features.SupportImpersonation.StartImpersonation;

public sealed class StartImpersonationHandler(
    ImpersonationSessionValidator validator,
    IImpersonationSessionStore sessionStore,
    IImpersonationAuditStore auditStore,
    IImpersonationSubjectDirectory subjectDirectory,
    IOpaqueSessionIdGenerator opaqueSessionIdGenerator,
    TimeProvider timeProvider,
    IOptions<ImpersonationOptions> options,
    ILogger<StartImpersonationHandler> logger) : IStartImpersonationHandler
{
    public async Task<Result<StartImpersonationResponse>> HandleAsync(
        StartImpersonationCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        cancellationToken.ThrowIfCancellationRequested();

        var actorResult = await validator.ValidateAdminActorAsync(
            command.User,
            command.SpoofedHeaderName,
            ImpersonationAuditActions.SessionStart,
            command.SubjectId,
            cancellationToken);

        if (actorResult.Status != ResultStatus.Success)
        {
            return MapFailure(actorResult);
        }

        var actorId = actorResult.Value;
        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        var settings = options.Value;

        if (command.SubjectId == Guid.Empty)
        {
            await AppendDenialAsync(
                actorId,
                Guid.Empty,
                "Target subject identifier is required.",
                nowUtc,
                cancellationToken);

            return Result<StartImpersonationResponse>.Validation("SubjectId must not be empty.");
        }

        var validatedReason = ImpersonationSession.ValidateReason(
            command.Reason,
            settings.MinReasonLength,
            settings.MaxReasonLength);

        if (validatedReason.Status != ResultStatus.Success)
        {
            await AppendDenialAsync(
                actorId,
                command.SubjectId,
                "Impersonation reason is missing or invalid.",
                nowUtc,
                cancellationToken);

            return Result<StartImpersonationResponse>.Validation(validatedReason.Error!);
        }

        var durationResult = ResolveDuration(command.DurationMinutes, settings);
        if (durationResult.Status != ResultStatus.Success)
        {
            await AppendDenialAsync(
                actorId,
                command.SubjectId,
                durationResult.Error!,
                nowUtc,
                cancellationToken);

            return Result<StartImpersonationResponse>.Validation(durationResult.Error!);
        }

        if (actorId == command.SubjectId)
        {
            await AppendDenialAsync(
                actorId,
                command.SubjectId,
                "Self-impersonation is forbidden.",
                nowUtc,
                cancellationToken);

            return Result<StartImpersonationResponse>.Forbidden(
                "An administrator cannot impersonate themselves.");
        }

        var subject = await subjectDirectory.FindByUserIdAsync(command.SubjectId, cancellationToken);
        if (subject is null)
        {
            await AppendDenialAsync(
                actorId,
                command.SubjectId,
                "Target subject was not found.",
                nowUtc,
                cancellationToken);

            return Result<StartImpersonationResponse>.NotFound(
                $"Subject {command.SubjectId} was not found.");
        }

        if (subject.HasRole(ImpersonationSecurityConstants.AdminRole)
            && !settings.AllowAdminToAdminImpersonation)
        {
            await AppendDenialAsync(
                actorId,
                command.SubjectId,
                "Impersonating another administrator is forbidden by security policy.",
                nowUtc,
                cancellationToken);

            return Result<StartImpersonationResponse>.Forbidden(
                "Administrators are not allowed to impersonate other administrators.");
        }

        var opaqueSessionId = opaqueSessionIdGenerator.Generate();
        var expiresAtUtc = nowUtc.Add(durationResult.Value);

        var sessionResult = ImpersonationSession.Create(
            Guid.NewGuid(),
            opaqueSessionId,
            actorId,
            subject.UserId,
            subject.StudentId,
            validatedReason.Value!,
            nowUtc,
            expiresAtUtc,
            settings.MinReasonLength,
            settings.MaxReasonLength,
            settings.MaxSessionDuration);

        if (sessionResult.Status != ResultStatus.Success)
        {
            await AppendDenialAsync(
                actorId,
                subject.UserId,
                sessionResult.Error ?? "Failed to create impersonation session.",
                nowUtc,
                cancellationToken);

            return sessionResult.Status == ResultStatus.Forbidden
                ? Result<StartImpersonationResponse>.Forbidden(sessionResult.Error!)
                : Result<StartImpersonationResponse>.Validation(sessionResult.Error!);
        }

        var session = sessionResult.Value!;
        var startAuditRecord = ImpersonationAuditRecord.Create(
            session.ActorId,
            session.SubjectId,
            session.Id,
            ImpersonationAuditActions.SessionStart,
            session.Reason,
            ImpersonationAuditOutcome.Allowed,
            nowUtc);

        ImpersonationSessionStartResult startOutcome;
        try
        {
            startOutcome = await sessionStore.TryStartWithAuditAsync(
                session,
                startAuditRecord,
                nowUtc,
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
                "Failed to atomically start support impersonation session {SessionId} for actor {ActorId} and subject {SubjectId}.",
                session.Id,
                session.ActorId,
                session.SubjectId);

            return Result<StartImpersonationResponse>.ServiceUnavailable(
                "Impersonation session could not be started because audit persistence failed.");
        }

        if (startOutcome.Status == ImpersonationSessionStartStatus.ActiveSessionAlreadyExists)
        {
            await AppendDenialAsync(
                actorId,
                command.SubjectId,
                "Nested impersonation is forbidden while an active session exists.",
                nowUtc,
                cancellationToken,
                startOutcome.ExistingActiveSessionId);

            return Result<StartImpersonationResponse>.Forbidden(
                "Nested impersonation is forbidden. Stop the active session before starting a new one.");
        }

        logger.LogInformation(
            "Support impersonation session {SessionId} started by actor {ActorId} for subject {SubjectId} until {ExpiresAtUtc:O}.",
            session.Id,
            session.ActorId,
            session.SubjectId,
            session.ExpiresAtUtc);

        return Result<StartImpersonationResponse>.Success(
            new StartImpersonationResponse(
                session.Id,
                session.OpaqueSessionId,
                session.ActorId,
                session.SubjectId,
                session.Reason,
                session.CreatedAtUtc,
                session.ExpiresAtUtc,
                session.Status,
                IsReadOnly: true));
    }

    private static Result<TimeSpan> ResolveDuration(
        int? requestedDurationMinutes,
        ImpersonationOptions settings)
    {
        if (requestedDurationMinutes is null)
        {
            return Result<TimeSpan>.Success(settings.DefaultSessionDuration);
        }

        if (requestedDurationMinutes.Value <= 0)
        {
            return Result<TimeSpan>.Validation(
                "Impersonation session duration must be greater than zero minutes.");
        }

        var requested = TimeSpan.FromMinutes(requestedDurationMinutes.Value);
        if (requested > settings.MaxSessionDuration)
        {
            return Result<TimeSpan>.Validation(
                $"Impersonation session duration cannot exceed {(int)settings.MaxSessionDuration.TotalMinutes} minutes.");
        }

        return Result<TimeSpan>.Success(requested);
    }

    private Task AppendDenialAsync(
        Guid actorId,
        Guid subjectId,
        string reason,
        DateTime nowUtc,
        CancellationToken cancellationToken,
        Guid? sessionId = null) =>
        auditStore.AppendAsync(
            ImpersonationAuditRecord.Create(
                actorId,
                subjectId,
                sessionId,
                ImpersonationAuditActions.SessionStart,
                reason,
                ImpersonationAuditOutcome.Denied,
                nowUtc),
            cancellationToken);

    private static Result<StartImpersonationResponse> MapFailure(Result<Guid> result) =>
        result.Status == ResultStatus.Unauthorized
            ? Result<StartImpersonationResponse>.Unauthorized(result.Error!)
            : Result<StartImpersonationResponse>.Forbidden(result.Error!);
}
