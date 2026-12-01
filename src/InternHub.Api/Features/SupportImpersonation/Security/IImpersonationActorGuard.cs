using System.Security.Claims;

namespace InternHub.Api.Features.SupportImpersonation.Security;

public enum ImpersonationActorStatus
{
    Authorized = 0,
    Unauthorized = 1,
    Forbidden = 2,
    NestedImpersonation = 3
}

public sealed class ImpersonationActorResolution
{
    private ImpersonationActorResolution(
        ImpersonationActorStatus status,
        Guid? actorId,
        Guid? observedCallerId,
        string? error)
    {
        Status = status;
        ActorId = actorId;
        ObservedCallerId = observedCallerId;
        Error = error;
    }

    public ImpersonationActorStatus Status { get; }

    public Guid? ActorId { get; }

    /// <summary>
    /// Best-effort parsed caller identifier for audit recording when an authenticated
    /// non-admin or nested-impersonation caller is denied.
    /// </summary>
    public Guid? ObservedCallerId { get; }

    public string? Error { get; }

    public static ImpersonationActorResolution Authorized(Guid actorId) =>
        new(ImpersonationActorStatus.Authorized, actorId, actorId, null);

    public static ImpersonationActorResolution Unauthorized(string error) =>
        new(ImpersonationActorStatus.Unauthorized, null, null, error);

    public static ImpersonationActorResolution Forbidden(string error, Guid? observedCallerId = null) =>
        new(ImpersonationActorStatus.Forbidden, null, observedCallerId, error);

    public static ImpersonationActorResolution NestedImpersonation(string error, Guid? observedCallerId = null) =>
        new(ImpersonationActorStatus.NestedImpersonation, null, observedCallerId, error);
}

public interface IImpersonationActorGuard
{
    ImpersonationActorResolution ResolveAuthenticatedAdmin(ClaimsPrincipal? principal);
}
