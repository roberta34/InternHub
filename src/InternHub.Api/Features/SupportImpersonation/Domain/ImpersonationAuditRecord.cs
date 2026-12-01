namespace InternHub.Api.Features.SupportImpersonation.Domain;

public sealed class ImpersonationAuditRecord
{
    public const int MaxActionLength = 128;
    public const int MaxReasonLength = 500;

    private ImpersonationAuditRecord()
    {
        Action = string.Empty;
        Reason = string.Empty;
    }

    private ImpersonationAuditRecord(
        Guid id,
        Guid actorId,
        Guid subjectId,
        Guid? impersonationSessionId,
        string action,
        string reason,
        ImpersonationAuditOutcome outcome,
        DateTime occurredAtUtc)
    {
        Id = id;
        ActorId = actorId;
        SubjectId = subjectId;
        ImpersonationSessionId = impersonationSessionId;
        Action = action;
        Reason = reason;
        Outcome = outcome;
        OccurredAtUtc = occurredAtUtc;
    }

    public Guid Id { get; private set; }

    public Guid ActorId { get; private set; }

    public Guid SubjectId { get; private set; }

    public Guid? ImpersonationSessionId { get; private set; }

    public string Action { get; private set; }

    public string Reason { get; private set; }

    public ImpersonationAuditOutcome Outcome { get; private set; }

    public DateTime OccurredAtUtc { get; private set; }

    public static ImpersonationAuditRecord Create(
        Guid actorId,
        Guid subjectId,
        Guid? impersonationSessionId,
        string action,
        string reason,
        ImpersonationAuditOutcome outcome,
        DateTime occurredAtUtc)
    {
        if (string.IsNullOrWhiteSpace(action))
        {
            throw new ArgumentException("Audit action is required.", nameof(action));
        }

        if (!Enum.IsDefined(outcome))
        {
            throw new ArgumentOutOfRangeException(nameof(outcome), "Audit outcome is invalid.");
        }

        if (occurredAtUtc.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("Audit timestamp must be in UTC.", nameof(occurredAtUtc));
        }

        var normalizedAction = SanitizeText(action, MaxActionLength);
        if (string.IsNullOrWhiteSpace(normalizedAction))
        {
            throw new ArgumentException("Audit action is required.", nameof(action));
        }

        var normalizedReason = SanitizeText(reason, MaxReasonLength);
        if (string.IsNullOrWhiteSpace(normalizedReason))
        {
            normalizedReason = "Not provided.";
        }

        return new ImpersonationAuditRecord(
            Guid.NewGuid(),
            actorId,
            subjectId,
            impersonationSessionId,
            normalizedAction,
            normalizedReason,
            outcome,
            occurredAtUtc);
    }

    private static string SanitizeText(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var sanitized = new string(
            value.Trim()
                .Select(ch => char.IsControl(ch) ? ' ' : ch)
                .ToArray())
            .Trim();

        return sanitized.Length <= maxLength ? sanitized : sanitized[..maxLength];
    }
}
