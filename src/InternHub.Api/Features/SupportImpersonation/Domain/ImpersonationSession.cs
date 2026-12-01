using InternHub.Api.Features.Shared;

namespace InternHub.Api.Features.SupportImpersonation.Domain;

public sealed class ImpersonationSession
{
    private const int MinOpaqueSessionIdLength = 32;
    private const int MaxOpaqueSessionIdLength = 128;

    private ImpersonationSession()
    {
        OpaqueSessionId = string.Empty;
        Reason = string.Empty;
    }

    private ImpersonationSession(
        Guid id,
        string opaqueSessionId,
        Guid actorId,
        Guid subjectId,
        Guid? subjectStudentId,
        string reason,
        DateTime createdAtUtc,
        DateTime expiresAtUtc)
    {
        Id = id;
        OpaqueSessionId = opaqueSessionId;
        ActorId = actorId;
        SubjectId = subjectId;
        SubjectStudentId = subjectStudentId;
        Reason = reason;
        CreatedAtUtc = createdAtUtc;
        ExpiresAtUtc = expiresAtUtc;
        Status = ImpersonationSessionStatus.Active;
        Version = 0;
    }

    public Guid Id { get; private set; }

    public string OpaqueSessionId { get; private set; }

    public Guid ActorId { get; private set; }

    public Guid SubjectId { get; private set; }

    public Guid? SubjectStudentId { get; private set; }

    public string Reason { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }

    public DateTime ExpiresAtUtc { get; private set; }

    public ImpersonationSessionStatus Status { get; private set; }

    public DateTime? EndedAtUtc { get; private set; }

    public string? RevocationReason { get; private set; }

    public int Version { get; private set; }

    public static Result<ImpersonationSession> Create(
        Guid id,
        string? opaqueSessionId,
        Guid actorId,
        Guid subjectId,
        Guid? subjectStudentId,
        string? reason,
        DateTime createdAtUtc,
        DateTime expiresAtUtc,
        int minReasonLength = 5,
        int maxReasonLength = 500,
        TimeSpan? maxDuration = null)
    {
        if (id == Guid.Empty)
        {
            return Result<ImpersonationSession>.Validation("Session identifier must not be empty.");
        }

        if (string.IsNullOrWhiteSpace(opaqueSessionId))
        {
            return Result<ImpersonationSession>.Validation("Opaque session identifier is required.");
        }

        var trimmedOpaqueId = opaqueSessionId.Trim();
        if (trimmedOpaqueId.Length < MinOpaqueSessionIdLength
            || trimmedOpaqueId.Length > MaxOpaqueSessionIdLength
            || ContainsControlCharacters(trimmedOpaqueId))
        {
            return Result<ImpersonationSession>.Validation("Opaque session identifier is invalid.");
        }

        if (actorId == Guid.Empty)
        {
            return Result<ImpersonationSession>.Validation("Actor identifier must not be empty.");
        }

        if (subjectId == Guid.Empty)
        {
            return Result<ImpersonationSession>.Validation("Subject identifier must not be empty.");
        }

        if (actorId == subjectId)
        {
            return Result<ImpersonationSession>.Forbidden("An administrator cannot impersonate themselves.");
        }

        if (subjectStudentId is Guid studentId && studentId == Guid.Empty)
        {
            return Result<ImpersonationSession>.Validation("Subject student identifier must not be empty when provided.");
        }

        var validatedReason = ValidateReason(reason, minReasonLength, maxReasonLength);
        if (validatedReason.Status != ResultStatus.Success)
        {
            return Result<ImpersonationSession>.Validation(validatedReason.Error!);
        }

        if (createdAtUtc.Kind != DateTimeKind.Utc)
        {
            return Result<ImpersonationSession>.Validation("Creation timestamp must be in UTC.");
        }

        if (expiresAtUtc.Kind != DateTimeKind.Utc)
        {
            return Result<ImpersonationSession>.Validation("Expiration timestamp must be in UTC.");
        }

        if (expiresAtUtc <= createdAtUtc)
        {
            return Result<ImpersonationSession>.Validation("Expiration timestamp must be after creation timestamp.");
        }

        if (maxDuration is TimeSpan limit && (expiresAtUtc - createdAtUtc) > limit)
        {
            return Result<ImpersonationSession>.Validation(
                $"Impersonation session duration cannot exceed {(int)limit.TotalMinutes} minutes.");
        }

        return Result<ImpersonationSession>.Success(new ImpersonationSession(
            id,
            trimmedOpaqueId,
            actorId,
            subjectId,
            subjectStudentId,
            validatedReason.Value!,
            createdAtUtc,
            expiresAtUtc));
    }

    public bool IsExpired(DateTime utcNow)
    {
        EnsureUtc(utcNow, nameof(utcNow));
        return Status == ImpersonationSessionStatus.Expired || utcNow >= ExpiresAtUtc;
    }

    public bool IsActiveAt(DateTime utcNow)
    {
        EnsureUtc(utcNow, nameof(utcNow));
        return Status == ImpersonationSessionStatus.Active && utcNow < ExpiresAtUtc;
    }

    public bool MarkExpired(DateTime utcNow)
    {
        EnsureUtc(utcNow, nameof(utcNow));

        if (Status != ImpersonationSessionStatus.Active || utcNow < ExpiresAtUtc)
        {
            return false;
        }

        Status = ImpersonationSessionStatus.Expired;
        EndedAtUtc = ExpiresAtUtc;
        Version++;
        return true;
    }

    public bool Stop(DateTime utcNow)
    {
        EnsureUtc(utcNow, nameof(utcNow));

        if (Status != ImpersonationSessionStatus.Active || utcNow >= ExpiresAtUtc)
        {
            return false;
        }

        Status = ImpersonationSessionStatus.Stopped;
        EndedAtUtc = utcNow;
        Version++;
        return true;
    }

    public bool Revoke(DateTime utcNow, string? revocationReason = null)
    {
        EnsureUtc(utcNow, nameof(utcNow));

        if (Status != ImpersonationSessionStatus.Active || utcNow >= ExpiresAtUtc)
        {
            return false;
        }

        Status = ImpersonationSessionStatus.Revoked;
        EndedAtUtc = utcNow;
        RevocationReason = SanitizeOptionalReason(revocationReason);
        Version++;
        return true;
    }

    internal ImpersonationSessionSnapshot CaptureSnapshot() =>
        new(Status, EndedAtUtc, RevocationReason, Version);

    internal void RestoreSnapshot(ImpersonationSessionSnapshot snapshot)
    {
        Status = snapshot.Status;
        EndedAtUtc = snapshot.EndedAtUtc;
        RevocationReason = snapshot.RevocationReason;
        Version = snapshot.Version;
    }

    internal readonly record struct ImpersonationSessionSnapshot(
        ImpersonationSessionStatus Status,
        DateTime? EndedAtUtc,
        string? RevocationReason,
        int Version);

    public static Result<string> ValidateReason(
        string? reason,
        int minLength = 5,
        int maxLength = 500)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            return Result<string>.Validation("A reason for impersonation is required.");
        }

        if (ContainsControlCharacters(reason))
        {
            return Result<string>.Validation("Impersonation reason must not contain control characters.");
        }

        var trimmed = reason.Trim();

        if (trimmed.Length < minLength)
        {
            return Result<string>.Validation(
                $"Impersonation reason must be at least {minLength} characters long.");
        }

        if (trimmed.Length > maxLength)
        {
            return Result<string>.Validation(
                $"Impersonation reason must be at most {maxLength} characters long.");
        }

        return Result<string>.Success(trimmed);
    }

    private static string? SanitizeOptionalReason(string? reason)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            return null;
        }

        var cleaned = new string(reason.Trim().Where(ch => !char.IsControl(ch)).ToArray());
        if (string.IsNullOrWhiteSpace(cleaned))
        {
            return null;
        }

        return cleaned.Length <= 500 ? cleaned : cleaned[..500];
    }

    private static bool ContainsControlCharacters(string value) =>
        value.Any(char.IsControl);

    private static void EnsureUtc(DateTime timestamp, string paramName)
    {
        if (timestamp.Kind != DateTimeKind.Utc)
        {
            throw new ArgumentException("Timestamp must be in UTC.", paramName);
        }
    }
}
