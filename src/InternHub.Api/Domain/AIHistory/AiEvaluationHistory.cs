
using InternHub.Api.Features.Shared;

namespace InternHub.Api.Domain.AIHistory;

public class AiEvaluationHistory
{
    public Guid Id { get; private set; }
    public Guid StudentId { get; private set; }
    public Guid OfferId { get; private set; }

    public string Provider { get; private set; } = string.Empty;
    public string PromptVersion { get; private set; } = string.Empty;

    public string CvFingerprint { get; private set; } = string.Empty;
    public int KeyVersion { get; private set; }

    public IReadOnlyList<string> MatchedSkillsNormalized { get; private set; }
        = Array.Empty<string>();

    public IReadOnlyList<string> MissingSkillsNormalized { get; private set; }
        = Array.Empty<string>();

    public DateTime EvaluatedAtUtc { get; private set; }
    public DateTime ExpiresAtUtc { get; private set; }

    public string ConsentVersion { get; private set; } = string.Empty;

    
    private AiEvaluationHistory()
    {
    }

    public static Result<AiEvaluationHistory> Create(
        Guid studentId,
        Guid offerId,
        string provider,
        string promptVersion,
        string cvFingerprint,
        int keyVersion,
        IReadOnlyList<string> matchedSkills,
        IReadOnlyList<string> missingSkills,
        DateTime evaluatedAtUtc,
        DateTime expiresAtUtc,
        string consentVersion)
    {
        if (studentId == Guid.Empty)
        {
            return Result<AiEvaluationHistory>.Validation(
                "StudentId must not be empty.");
        }

        if (offerId == Guid.Empty)
        {
            return Result<AiEvaluationHistory>.Validation(
                "OfferId must not be empty.");
        }

        if (string.IsNullOrWhiteSpace(provider))
        {
            return Result<AiEvaluationHistory>.Validation(
                "Provider is required.");
        }

        if (string.IsNullOrWhiteSpace(promptVersion))
        {
            return Result<AiEvaluationHistory>.Validation(
                "Prompt version is required.");
        }

        if (string.IsNullOrWhiteSpace(cvFingerprint) ||
            cvFingerprint.Length != 64 ||
            !cvFingerprint.All(Uri.IsHexDigit))
        {
            return Result<AiEvaluationHistory>.Validation(
                "CV fingerprint must be a valid SHA-256 hexadecimal value.");
        }

        if (keyVersion <= 0)
        {
            return Result<AiEvaluationHistory>.Validation(
                "Key version must be greater than zero.");
        }

        if (matchedSkills is null || missingSkills is null)
        {
            return Result<AiEvaluationHistory>.Validation(
                "Skill collections are required.");
        }

        if (matchedSkills.Any(string.IsNullOrWhiteSpace) ||
            missingSkills.Any(string.IsNullOrWhiteSpace))
        {
            return Result<AiEvaluationHistory>.Validation(
                "Skills must not contain empty values.");
        }

        if (evaluatedAtUtc.Kind != DateTimeKind.Utc ||
            expiresAtUtc.Kind != DateTimeKind.Utc)
        {
            return Result<AiEvaluationHistory>.Validation(
                "Evaluation and expiration dates must be UTC.");
        }

        if (expiresAtUtc <= evaluatedAtUtc)
        {
            return Result<AiEvaluationHistory>.Validation(
                "Expiration date must be after evaluation date.");
        }

        if (string.IsNullOrWhiteSpace(consentVersion))
        {
            return Result<AiEvaluationHistory>.Validation(
                "Consent version is required.");
        }

        var history = new AiEvaluationHistory
        {
            Id = Guid.NewGuid(),
            StudentId = studentId,
            OfferId = offerId,
            Provider = provider.Trim(),
            PromptVersion = promptVersion.Trim(),
            CvFingerprint = cvFingerprint.ToLowerInvariant(),
            KeyVersion = keyVersion,
            MatchedSkillsNormalized = Array.AsReadOnly(
                matchedSkills.ToArray()),
            MissingSkillsNormalized = Array.AsReadOnly(
                missingSkills.ToArray()),
            EvaluatedAtUtc = evaluatedAtUtc,
            ExpiresAtUtc = expiresAtUtc,
            ConsentVersion = consentVersion.Trim()
        };

        return Result<AiEvaluationHistory>.Success(history);
    }
}
