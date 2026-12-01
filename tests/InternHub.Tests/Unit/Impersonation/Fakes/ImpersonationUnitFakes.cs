using System.Security.Claims;
using InternHub.Api.Features.SupportImpersonation.Domain;
using InternHub.Api.Features.SupportImpersonation.Security;
using InternHub.Api.Infrastructure.Identity.Impersonation;

namespace InternHub.Tests.Unit.Impersonation.Fakes;

internal sealed class ControllableTimeProvider(DateTime initialUtc) : TimeProvider
{
    private DateTimeOffset _utcNow = new(DateTime.SpecifyKind(initialUtc, DateTimeKind.Utc));

    public override DateTimeOffset GetUtcNow() => _utcNow;

    public void Advance(TimeSpan delta)
    {
        _utcNow = _utcNow.Add(delta);
    }

    public void SetUtcNow(DateTime utcNow)
    {
        _utcNow = new DateTimeOffset(DateTime.SpecifyKind(utcNow, DateTimeKind.Utc));
    }
}

internal sealed class FakeOpaqueSessionIdGenerator : IOpaqueSessionIdGenerator
{
    private int _counter;

    public string Generate()
    {
        _counter++;
        return $"opaque_session_token_{_counter:D4}_1234567890abcdef1234567890";
    }
}

internal sealed class FakeImpersonationSubjectDirectory : IImpersonationSubjectDirectory
{
    private readonly Dictionary<Guid, ImpersonationSubjectInfo> _subjects = new();

    public void Seed(ImpersonationSubjectInfo subject)
    {
        _subjects[subject.UserId] = subject;
    }

    public Task<ImpersonationSubjectInfo?> FindByUserIdAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _subjects.TryGetValue(userId, out var subject);
        return Task.FromResult(subject);
    }
}

internal sealed class FakeImpersonationSessionStore(
    IImpersonationAuditStore? auditStore = null) : IImpersonationSessionStore
{
    private readonly InMemoryImpersonationSessionStore _inner = new(auditStore);
    private readonly Lock _trackingGate = new();
    private readonly HashSet<string> _trackedOpaqueIds = new(StringComparer.Ordinal);

    public IReadOnlyCollection<ImpersonationSession> Sessions
    {
        get
        {
            string[] ids;
            lock (_trackingGate)
            {
                ids = _trackedOpaqueIds.ToArray();
            }

            var list = new List<ImpersonationSession>();
            foreach (var id in ids)
            {
                var found = _inner.FindByOpaqueIdAsync(id).GetAwaiter().GetResult();
                if (found is not null)
                {
                    list.Add(found);
                }
            }

            return list;
        }
    }

    public async Task AddAsync(
        ImpersonationSession session,
        CancellationToken cancellationToken = default)
    {
        await _inner.AddAsync(session, cancellationToken);
        lock (_trackingGate)
        {
            _trackedOpaqueIds.Add(session.OpaqueSessionId);
        }
    }

    public async Task<ImpersonationSessionStartResult> TryStartWithAuditAsync(
        ImpersonationSession session,
        ImpersonationAuditRecord startAuditRecord,
        DateTime nowUtc,
        CancellationToken cancellationToken = default)
    {
        var result = await _inner.TryStartWithAuditAsync(session, startAuditRecord, nowUtc, cancellationToken);
        if (result.Status == ImpersonationSessionStartStatus.Started)
        {
            lock (_trackingGate)
            {
                _trackedOpaqueIds.Add(session.OpaqueSessionId);
            }
        }

        return result;
    }

    public Task<ImpersonationSessionTransitionResult> TryTransitionWithAuditAsync(
        string opaqueSessionId,
        ImpersonationSessionTransitionKind transition,
        DateTime nowUtc,
        string? revocationReason = null,
        CancellationToken cancellationToken = default) =>
        _inner.TryTransitionWithAuditAsync(opaqueSessionId, transition, nowUtc, revocationReason, cancellationToken);

    public Task<ImpersonationSession?> FindByOpaqueIdAsync(
        string opaqueSessionId,
        CancellationToken cancellationToken = default) =>
        _inner.FindByOpaqueIdAsync(opaqueSessionId, cancellationToken);

    public Task<ImpersonationSession?> FindActiveByActorIdAsync(
        Guid actorId,
        CancellationToken cancellationToken = default) =>
        _inner.FindActiveByActorIdAsync(actorId, cancellationToken);

    public Task UpdateAsync(
        ImpersonationSession session,
        CancellationToken cancellationToken = default) =>
        _inner.UpdateAsync(session, cancellationToken);
}

internal sealed class FailingImpersonationAuditStore(
    string? failOnAction = null) : IImpersonationAuditStore
{
    private readonly List<ImpersonationAuditRecord> _records = [];

    public IReadOnlyList<ImpersonationAuditRecord> Records => _records.AsReadOnly();

    public Task AppendAsync(
        ImpersonationAuditRecord record,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (failOnAction is null || string.Equals(record.Action, failOnAction, StringComparison.Ordinal))
        {
            throw new IOException("Simulated audit store persistence failure.");
        }

        _records.Add(record);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<ImpersonationAuditRecord>> GetBySessionIdAsync(
        Guid impersonationSessionId,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<ImpersonationAuditRecord>>(
            _records.Where(record => record.ImpersonationSessionId == impersonationSessionId).ToArray());

    public Task<IReadOnlyList<ImpersonationAuditRecord>> GetByActorIdAsync(
        Guid actorId,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<ImpersonationAuditRecord>>(
            _records.Where(record => record.ActorId == actorId).ToArray());

    public Task<IReadOnlyList<ImpersonationAuditRecord>> GetAllAsync(
        CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<ImpersonationAuditRecord>>(_records.ToArray());
}

internal sealed class FakeImpersonationAuditStore : IImpersonationAuditStore
{
    private readonly List<ImpersonationAuditRecord> _records = [];

    public IReadOnlyList<ImpersonationAuditRecord> Records => _records.AsReadOnly();

    public Task AppendAsync(
        ImpersonationAuditRecord record,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _records.Add(record);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<ImpersonationAuditRecord>> GetBySessionIdAsync(
        Guid impersonationSessionId,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        IReadOnlyList<ImpersonationAuditRecord> result = _records
            .Where(record => record.ImpersonationSessionId == impersonationSessionId)
            .OrderBy(record => record.OccurredAtUtc)
            .ThenBy(record => record.Id)
            .ToArray();

        return Task.FromResult(result);
    }

    public Task<IReadOnlyList<ImpersonationAuditRecord>> GetByActorIdAsync(
        Guid actorId,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        IReadOnlyList<ImpersonationAuditRecord> result = _records
            .Where(record => record.ActorId == actorId)
            .OrderBy(record => record.OccurredAtUtc)
            .ThenBy(record => record.Id)
            .ToArray();

        return Task.FromResult(result);
    }

    public Task<IReadOnlyList<ImpersonationAuditRecord>> GetAllAsync(
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        IReadOnlyList<ImpersonationAuditRecord> result = _records
            .OrderBy(record => record.OccurredAtUtc)
            .ThenBy(record => record.Id)
            .ToArray();

        return Task.FromResult(result);
    }
}

internal static class ImpersonationPrincipalFactory
{
    public static ClaimsPrincipal Anonymous() => new(new ClaimsIdentity());

    public static ClaimsPrincipal Admin(Guid adminId, params Claim[] extraClaims)
    {
        var claims = new List<Claim>
        {
            new(ImpersonationSecurityConstants.SubjectClaimType, adminId.ToString("D")),
            new(ClaimTypes.NameIdentifier, adminId.ToString("D")),
            new(ImpersonationSecurityConstants.RoleClaimType, ImpersonationSecurityConstants.AdminRole)
        };
        claims.AddRange(extraClaims);

        return new ClaimsPrincipal(new ClaimsIdentity(
            claims,
            authenticationType: "TestBearer",
            nameType: ClaimTypes.Name,
            roleType: ImpersonationSecurityConstants.RoleClaimType));
    }

    public static ClaimsPrincipal Student(Guid userId, Guid studentId) =>
        new(new ClaimsIdentity(
            [
                new Claim(ImpersonationSecurityConstants.SubjectClaimType, userId.ToString("D")),
                new Claim(ClaimTypes.NameIdentifier, userId.ToString("D")),
                new Claim(ImpersonationSecurityConstants.StudentIdClaimType, studentId.ToString("D")),
                new Claim(ImpersonationSecurityConstants.RoleClaimType, ImpersonationSecurityConstants.StudentRole)
            ],
            authenticationType: "TestBearer",
            nameType: ClaimTypes.Name,
            roleType: ImpersonationSecurityConstants.RoleClaimType));

    public static ClaimsPrincipal Recruiter(Guid userId, Guid recruiterId) =>
        new(new ClaimsIdentity(
            [
                new Claim(ImpersonationSecurityConstants.SubjectClaimType, userId.ToString("D")),
                new Claim(ClaimTypes.NameIdentifier, userId.ToString("D")),
                new Claim(ImpersonationSecurityConstants.RecruiterIdClaimType, recruiterId.ToString("D")),
                new Claim(ImpersonationSecurityConstants.RoleClaimType, ImpersonationSecurityConstants.RecruiterRole)
            ],
            authenticationType: "TestBearer",
            nameType: ClaimTypes.Name,
            roleType: ImpersonationSecurityConstants.RoleClaimType));
}
