using InternHub.Api.Domain.AIHistory;
using InternHub.Api.Features.InternshipCandidacies.StudentAccess;
using InternHub.Api.Features.Shared;
using InternHub.Api.Infrastructure.AI.History;

namespace InternHub.Api.Features.AIHistory.SaveEvaluation;

public sealed class SaveEvaluationHandler(
    IAiEvaluationHistoryRepository historyRepository,
    IStudentAccessGuard studentAccessGuard,
    ICvFingerprintService fingerprintService,
    IAiEvaluationHistoryRetentionPolicy retentionPolicy,
    TimeProvider timeProvider) : ISaveEvaluationHandler
{
    public async Task<Result<SaveEvaluationResponse>> HandleAsync(
        SaveEvaluationCommand command,
        CancellationToken cancellationToken = default)
    {
        if (!command.HasOptedIn)
        {
            return Result<SaveEvaluationResponse>.Success(
                new SaveEvaluationResponse(null, false));
        }

        cancellationToken.ThrowIfCancellationRequested();

        var access = await studentAccessGuard.ResolveAuthenticatedStudentAsync(
            command.User,
            cancellationToken);

        if (access.Status == StudentAccessStatus.Unauthorized)
        {
            return Result<SaveEvaluationResponse>.Unauthorized(
                access.Error ?? "Authentication is required.");
        }

        if (access.Status == StudentAccessStatus.Forbidden ||
            access.StudentId is null)
        {
            return Result<SaveEvaluationResponse>.Forbidden(
                access.Error ?? "An authenticated student identity is required.");
        }

        if (string.IsNullOrWhiteSpace(command.RawCvContent))
        {
            return Result<SaveEvaluationResponse>.Validation(
                "CV content is required.");
        }

        if (!TryNormalizeSkills(command.MatchedSkills, out var matchedSkills) ||
            !TryNormalizeSkills(command.MissingSkills, out var missingSkills))
        {
            return Result<SaveEvaluationResponse>.Validation(
                "Skill collections must be provided and contain no empty values.");
        }

        CvFingerprint fingerprint;

        try
        {
            fingerprint = fingerprintService.CreateFingerprint(command.RawCvContent);
        }
        catch (ArgumentException)
        {
            return Result<SaveEvaluationResponse>.Validation(
                "CV content is invalid.");
        }
        catch (InvalidOperationException)
        {
            return Result<SaveEvaluationResponse>.ServiceUnavailable(
                "CV fingerprinting is unavailable.");
        }

        var evaluatedAtUtc = timeProvider.GetUtcNow().UtcDateTime;
        DateTime expiresAtUtc;

        try
        {
            expiresAtUtc = retentionPolicy.CalculateExpiration(evaluatedAtUtc);
        }
        catch (ArgumentOutOfRangeException)
        {
            return Result<SaveEvaluationResponse>.Validation(
                "The configured AI history retention period is invalid.");
        }
        catch (InvalidOperationException)
        {
            return Result<SaveEvaluationResponse>.ServiceUnavailable(
                "AI history retention is unavailable.");
        }

        var historyResult = AiEvaluationHistory.Create(
            access.StudentId.Value,
            command.OfferId,
            command.Provider,
            command.PromptVersion,
            fingerprint.Value,
            fingerprint.KeyVersion,
            matchedSkills,
            missingSkills,
            evaluatedAtUtc,
            expiresAtUtc,
            command.ConsentVersion);

        if (historyResult.Status != ResultStatus.Success)
        {
            return Result<SaveEvaluationResponse>.Validation(
                historyResult.Error ?? "AI evaluation history is invalid.");
        }

        var history = historyResult.Value!;
        var added = await historyRepository.AddAsync(history, cancellationToken);

        if (!added)
        {
            return Result<SaveEvaluationResponse>.ServiceUnavailable(
                "AI evaluation history could not be saved.");
        }

        return Result<SaveEvaluationResponse>.Success(
            new SaveEvaluationResponse(history.Id, true));
    }

    private static bool TryNormalizeSkills(
        IReadOnlyList<string>? skills,
        out IReadOnlyList<string> normalizedSkills)
    {
        normalizedSkills = Array.Empty<string>();

        if (skills is null)
        {
            return false;
        }

        var result = new List<string>(skills.Count);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var skill in skills)
        {
            if (string.IsNullOrWhiteSpace(skill))
            {
                return false;
            }

            var normalizedSkill = skill.Trim();

            if (seen.Add(normalizedSkill))
            {
                result.Add(normalizedSkill);
            }
        }

        normalizedSkills = result.AsReadOnly();
        return true;
    }
}
