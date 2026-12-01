using InternHub.Api.Features.Shared;
using InternHub.Api.Features.SupportImpersonation.Domain;
using InternHub.Api.Features.SupportImpersonation.Security;
using InternHub.Domain.Students;

namespace InternHub.Api.Features.SupportImpersonation.ReadImpersonatedStudentProfile;

public sealed class ReadImpersonatedStudentProfileHandler(
    ImpersonationSessionValidator validator,
    IImpersonationOperationAuthorizer operationAuthorizer,
    IImpersonationAuditStore auditStore,
    IStudentRepository studentRepository,
    TimeProvider timeProvider) : IReadImpersonatedStudentProfileHandler
{
    public async Task<Result<ImpersonatedStudentProfileResponse>> HandleAsync(
        ReadImpersonatedStudentProfileQuery query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        cancellationToken.ThrowIfCancellationRequested();

        var actorResult = await validator.ValidateAdminActorAsync(
            query.User,
            query.SpoofedHeaderName,
            ImpersonationAuditActions.SupportReadStudentProfile,
            Guid.Empty,
            cancellationToken);

        if (actorResult.Status != ResultStatus.Success)
        {
            return MapActorFailure(actorResult);
        }

        var sessionResult = await validator.ValidateOwnedSessionAsync(
            actorResult.Value,
            query.OpaqueSessionId,
            requireActive: true,
            ImpersonationAuditActions.SupportReadStudentProfile,
            cancellationToken);

        if (sessionResult.Status != ResultStatus.Success)
        {
            return MapSessionFailure(sessionResult);
        }

        var session = sessionResult.Value!;
        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;

        var decision = operationAuthorizer.Authorize(
            SupportImpersonationOperation.ViewStudentProfile,
            query.HttpMethod);

        if (!decision.IsAllowed)
        {
            await auditStore.AppendAsync(
                ImpersonationAuditRecord.Create(
                    session.ActorId,
                    session.SubjectId,
                    session.Id,
                    ImpersonationAuditActions.OperationDenied,
                    decision.Reason,
                    ImpersonationAuditOutcome.Denied,
                    nowUtc),
                cancellationToken);

            return Result<ImpersonatedStudentProfileResponse>.Forbidden(decision.Reason);
        }

        if (session.SubjectStudentId is null)
        {
            await auditStore.AppendAsync(
                ImpersonationAuditRecord.Create(
                    session.ActorId,
                    session.SubjectId,
                    session.Id,
                    ImpersonationAuditActions.SupportReadStudentProfile,
                    "Impersonated subject does not have an associated student profile.",
                    ImpersonationAuditOutcome.Denied,
                    nowUtc),
                cancellationToken);

            return Result<ImpersonatedStudentProfileResponse>.Forbidden(
                "The impersonated subject is not associated with a student profile.");
        }

        if (query.RequestedStudentId is Guid requestedStudentId
            && requestedStudentId != session.SubjectStudentId.Value)
        {
            await auditStore.AppendAsync(
                ImpersonationAuditRecord.Create(
                    session.ActorId,
                    session.SubjectId,
                    session.Id,
                    ImpersonationAuditActions.SupportReadStudentProfile,
                    "Cross-subject student profile access is forbidden.",
                    ImpersonationAuditOutcome.Denied,
                    nowUtc),
                cancellationToken);

            return Result<ImpersonatedStudentProfileResponse>.Forbidden(
                "Cross-subject access is forbidden during impersonation.");
        }

        var student = studentRepository.GetById(session.SubjectStudentId.Value);
        if (student is null)
        {
            await auditStore.AppendAsync(
                ImpersonationAuditRecord.Create(
                    session.ActorId,
                    session.SubjectId,
                    session.Id,
                    ImpersonationAuditActions.SupportReadStudentProfile,
                    "Impersonated student profile was not found.",
                    ImpersonationAuditOutcome.Denied,
                    nowUtc),
                cancellationToken);

            return Result<ImpersonatedStudentProfileResponse>.NotFound(
                $"Student profile for subject {session.SubjectId} was not found.");
        }

        await auditStore.AppendAsync(
            ImpersonationAuditRecord.Create(
                session.ActorId,
                session.SubjectId,
                session.Id,
                ImpersonationAuditActions.SupportReadStudentProfile,
                session.Reason,
                ImpersonationAuditOutcome.Allowed,
                nowUtc),
            cancellationToken);

        return Result<ImpersonatedStudentProfileResponse>.Success(
            new ImpersonatedStudentProfileResponse(
                session.Id,
                session.ActorId,
                session.SubjectId,
                student.Id,
                student.FullName,
                student.Email,
                IsReadOnlyImpersonation: true));
    }

    private static Result<ImpersonatedStudentProfileResponse> MapActorFailure(Result<Guid> result) =>
        result.Status == ResultStatus.Unauthorized
            ? Result<ImpersonatedStudentProfileResponse>.Unauthorized(result.Error!)
            : Result<ImpersonatedStudentProfileResponse>.Forbidden(result.Error!);

    private static Result<ImpersonatedStudentProfileResponse> MapSessionFailure(
        Result<ImpersonationSession> result) => result.Status switch
    {
        ResultStatus.Validation => Result<ImpersonatedStudentProfileResponse>.Validation(result.Error!),
        ResultStatus.NotFound => Result<ImpersonatedStudentProfileResponse>.NotFound(result.Error!),
        ResultStatus.Unauthorized => Result<ImpersonatedStudentProfileResponse>.Unauthorized(result.Error!),
        ResultStatus.ServiceUnavailable => Result<ImpersonatedStudentProfileResponse>.ServiceUnavailable(result.Error!),
        _ => Result<ImpersonatedStudentProfileResponse>.Forbidden(result.Error!)
    };
}
