using System.Security.Claims;
using InternHub.Api.Features.InternshipCandidacies.StudentAccess;
using InternHub.Api.Features.Shared;

namespace InternHub.Api.Features.InternshipCandidacies.CreateInternshipCandidacy;

public static class Endpoint
{
    public static void Map(RouteGroupBuilder api) =>
        api.MapPost("/candidacies", async (
            CreateInternshipCandidacyRequest request,
            ClaimsPrincipal user,
            IStudentAccessGuard studentAccessGuard,
            ICreateInternshipCandidacyHandler handler,
            CancellationToken cancellationToken) =>
        {
            var access = request.StudentId is Guid requestedStudentId
                ? await studentAccessGuard.AuthorizeStudentAccessAsync(user, requestedStudentId, cancellationToken)
                : await studentAccessGuard.ResolveAuthenticatedStudentAsync(user, cancellationToken);

            if (access.Status == StudentAccessStatus.Unauthorized)
            {
                return Result<CreateInternshipCandidacyResponse>.Unauthorized(access.Error!).ToFailure();
            }

            if (access.Status != StudentAccessStatus.Authorized || access.StudentId is not Guid studentId ||
                user.IsInRole("Admin"))
            {
                return Result<CreateInternshipCandidacyResponse>.Forbidden(
                    access.Error ?? "Only an authenticated student can submit a candidacy.").ToFailure();
            }

            var result = await handler.HandleAsync(
                new CreateInternshipCandidacyCommand(studentId, request.OfferId),
                cancellationToken);

            return result.Status == ResultStatus.Success
                ? Results.Created($"/api/v1/candidacies/{result.Value!.Id}", result.Value)
                : result.ToFailure();
        }).RequireAuthorization();
}
