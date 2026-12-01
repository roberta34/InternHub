using InternHub.Api.Domain.InternshipCandidacies;
using InternHub.Api.Domain.Offers;
using InternHub.Api.Features.Shared;
using InternHub.Api.Features.SupportImpersonation.Domain;
using InternHub.Api.Features.SupportImpersonation.Security;
using InternHub.Domain.Students;

namespace InternHub.Api.Features.SupportImpersonation.ReadImpersonatedStudentCandidacies;

public sealed class ReadImpersonatedStudentCandidaciesHandler(
    ImpersonationSessionValidator validator,
    IImpersonationOperationAuthorizer operationAuthorizer,
    IImpersonationAuditStore auditStore,
    IStudentRepository studentRepository,
    IInternshipCandidacyRepository candidacyRepository,
    IOfferRepository offerRepository,
    TimeProvider timeProvider) : IReadImpersonatedStudentCandidaciesHandler
{
    public async Task<Result<ImpersonatedStudentCandidaciesResponse>> HandleAsync(
        ReadImpersonatedStudentCandidaciesQuery query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        cancellationToken.ThrowIfCancellationRequested();

        var actorResult = await validator.ValidateAdminActorAsync(
            query.User,
            query.SpoofedHeaderName,
            ImpersonationAuditActions.SupportReadStudentCandidacies,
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
            ImpersonationAuditActions.SupportReadStudentCandidacies,
            cancellationToken);

        if (sessionResult.Status != ResultStatus.Success)
        {
            return MapSessionFailure(sessionResult);
        }

        var session = sessionResult.Value!;
        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;

        var decision = operationAuthorizer.Authorize(
            SupportImpersonationOperation.ViewStudentCandidacies,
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

            return Result<ImpersonatedStudentCandidaciesResponse>.Forbidden(decision.Reason);
        }

        if (session.SubjectStudentId is null)
        {
            await auditStore.AppendAsync(
                ImpersonationAuditRecord.Create(
                    session.ActorId,
                    session.SubjectId,
                    session.Id,
                    ImpersonationAuditActions.SupportReadStudentCandidacies,
                    "Impersonated subject does not have an associated student profile.",
                    ImpersonationAuditOutcome.Denied,
                    nowUtc),
                cancellationToken);

            return Result<ImpersonatedStudentCandidaciesResponse>.Forbidden(
                "The impersonated subject is not associated with a student profile.");
        }

        var student = studentRepository.GetById(session.SubjectStudentId.Value);
        if (student is null)
        {
            await auditStore.AppendAsync(
                ImpersonationAuditRecord.Create(
                    session.ActorId,
                    session.SubjectId,
                    session.Id,
                    ImpersonationAuditActions.SupportReadStudentCandidacies,
                    "Impersonated student profile was not found.",
                    ImpersonationAuditOutcome.Denied,
                    nowUtc),
                cancellationToken);

            return Result<ImpersonatedStudentCandidaciesResponse>.NotFound(
                $"Student profile for subject {session.SubjectId} was not found.");
        }

        var candidacies = candidacyRepository.GetByStudent(student.Id);
        var items = candidacies
            .OrderByDescending(candidacy => candidacy.ApplicationDate)
            .ThenBy(candidacy => candidacy.Id)
            .Select(candidacy =>
            {
                var offer = offerRepository.GetById(candidacy.OfferId);
                return new ImpersonatedStudentCandidacyItem(
                    candidacy.Id,
                    candidacy.OfferId,
                    offer?.Title ?? "Unknown offer",
                    offer?.CompanyName ?? "Unknown company",
                    candidacy.ApplicationDate,
                    candidacy.Status);
            })
            .ToArray();

        await auditStore.AppendAsync(
            ImpersonationAuditRecord.Create(
                session.ActorId,
                session.SubjectId,
                session.Id,
                ImpersonationAuditActions.SupportReadStudentCandidacies,
                session.Reason,
                ImpersonationAuditOutcome.Allowed,
                nowUtc),
            cancellationToken);

        return Result<ImpersonatedStudentCandidaciesResponse>.Success(
            new ImpersonatedStudentCandidaciesResponse(
                session.Id,
                session.ActorId,
                session.SubjectId,
                student.Id,
                IsReadOnlyImpersonation: true,
                items));
    }

    private static Result<ImpersonatedStudentCandidaciesResponse> MapActorFailure(Result<Guid> result) =>
        result.Status == ResultStatus.Unauthorized
            ? Result<ImpersonatedStudentCandidaciesResponse>.Unauthorized(result.Error!)
            : Result<ImpersonatedStudentCandidaciesResponse>.Forbidden(result.Error!);

    private static Result<ImpersonatedStudentCandidaciesResponse> MapSessionFailure(
        Result<ImpersonationSession> result) => result.Status switch
    {
        ResultStatus.Validation => Result<ImpersonatedStudentCandidaciesResponse>.Validation(result.Error!),
        ResultStatus.NotFound => Result<ImpersonatedStudentCandidaciesResponse>.NotFound(result.Error!),
        ResultStatus.Unauthorized => Result<ImpersonatedStudentCandidaciesResponse>.Unauthorized(result.Error!),
        ResultStatus.ServiceUnavailable => Result<ImpersonatedStudentCandidaciesResponse>.ServiceUnavailable(result.Error!),
        _ => Result<ImpersonatedStudentCandidaciesResponse>.Forbidden(result.Error!)
    };
}
