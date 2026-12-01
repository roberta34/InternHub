using System.Security.Claims;
using InternHub.Api.Features.SupportImpersonation.Domain;
using InternHub.Api.Features.SupportImpersonation.Security;

namespace InternHub.Api.Infrastructure.Identity.Impersonation;

/// <summary>
/// Fail-closed administrator actor resolver. Derives the real actor exclusively from
/// the validated authenticated principal without mutating HttpContext.User or ClaimsPrincipal.
/// </summary>
public sealed class ClaimsPrincipalImpersonationActorGuard : IImpersonationActorGuard
{
    public ImpersonationActorResolution ResolveAuthenticatedAdmin(ClaimsPrincipal? principal)
    {
        var authenticatedIdentities = principal?.Identities
            .Where(identity => identity.IsAuthenticated)
            .ToArray();

        if (authenticatedIdentities is null || authenticatedIdentities.Length == 0)
        {
            return ImpersonationActorResolution.Unauthorized(
                "Authentication is required to access support impersonation.");
        }

        var observedCallerId = TryExtractBestEffortCallerId(authenticatedIdentities);

        if (HasNestedImpersonationClaim(authenticatedIdentities))
        {
            return ImpersonationActorResolution.NestedImpersonation(
                "Nested impersonation is forbidden.",
                observedCallerId);
        }

        if (!TrySelectSingleAdminIdentity(authenticatedIdentities, out var adminIdentity))
        {
            return ImpersonationActorResolution.Forbidden(
                "An unambiguous authenticated administrator identity is required.",
                observedCallerId);
        }

        if (!TryExtractActorId(adminIdentity, out var actorId))
        {
            return ImpersonationActorResolution.Forbidden(
                "Authenticated administrator identity is missing a valid actor identifier.",
                observedCallerId);
        }

        return ImpersonationActorResolution.Authorized(actorId);
    }

    private static bool HasNestedImpersonationClaim(ClaimsIdentity[] identities) =>
        identities.Any(identity => identity.Claims.Any(claim =>
            ImpersonationSecurityConstants.NestedImpersonationClaimTypes.Any(
                marker => string.Equals(claim.Type, marker, StringComparison.OrdinalIgnoreCase))));

    private static bool TrySelectSingleAdminIdentity(
        ClaimsIdentity[] authenticatedIdentities,
        out ClaimsIdentity selectedIdentity)
    {
        selectedIdentity = null!;

        if (authenticatedIdentities.Any(HasNonAdminApplicationRole))
        {
            return false;
        }

        var eligibleIdentities = authenticatedIdentities
            .Where(HasValidAdminRole)
            .ToArray();

        if (eligibleIdentities.Length != 1)
        {
            return false;
        }

        var candidate = eligibleIdentities[0];

        var otherIdentitiesCarryIdentifiers = authenticatedIdentities
            .Where(identity => !ReferenceEquals(identity, candidate))
            .Any(identity => identity.Claims.Any(claim =>
                IsClaimType(claim, ImpersonationSecurityConstants.SubjectClaimType) ||
                IsClaimType(claim, ClaimTypes.NameIdentifier) ||
                IsClaimType(claim, ImpersonationSecurityConstants.StudentIdClaimType) ||
                IsClaimType(claim, ImpersonationSecurityConstants.RecruiterIdClaimType)));

        if (otherIdentitiesCarryIdentifiers)
        {
            return false;
        }

        if (candidate.Claims.Any(claim =>
                IsClaimType(claim, ImpersonationSecurityConstants.StudentIdClaimType) ||
                IsClaimType(claim, ImpersonationSecurityConstants.RecruiterIdClaimType)))
        {
            return false;
        }

        selectedIdentity = candidate;
        return true;
    }

    private static bool HasNonAdminApplicationRole(ClaimsIdentity identity) =>
        GetRoleClaimValues(identity).Any(role =>
            string.Equals(role, ImpersonationSecurityConstants.StudentRole, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(role, ImpersonationSecurityConstants.RecruiterRole, StringComparison.OrdinalIgnoreCase));

    private static bool HasValidAdminRole(ClaimsIdentity identity)
    {
        var roles = GetRoleClaimValues(identity);
        if (roles.Length == 0 || roles.Any(string.IsNullOrWhiteSpace))
        {
            return false;
        }

        return roles.Any(role =>
                   string.Equals(role, ImpersonationSecurityConstants.AdminRole, StringComparison.OrdinalIgnoreCase))
               && !HasNonAdminApplicationRole(identity);
    }

    private static string[] GetRoleClaimValues(ClaimsIdentity identity) =>
        identity.Claims
            .Where(claim =>
                IsClaimType(claim, ClaimTypes.Role) ||
                IsClaimType(claim, identity.RoleClaimType) ||
                IsClaimType(claim, ImpersonationSecurityConstants.RoleClaimType))
            .Select(claim => claim.Value)
            .ToArray();

    private static bool TryExtractActorId(ClaimsIdentity identity, out Guid actorId)
    {
        actorId = Guid.Empty;

        var subjects = identity.Claims
            .Where(claim => IsClaimType(claim, ImpersonationSecurityConstants.SubjectClaimType))
            .Select(claim => claim.Value)
            .ToArray();

        var nameIdentifiers = identity.Claims
            .Where(claim => IsClaimType(claim, ClaimTypes.NameIdentifier))
            .Select(claim => claim.Value)
            .ToArray();

        if (subjects.Length > 1 || nameIdentifiers.Length > 1
            || subjects.Any(string.IsNullOrWhiteSpace)
            || nameIdentifiers.Any(string.IsNullOrWhiteSpace))
        {
            return false;
        }

        if (subjects.Length == 1 && nameIdentifiers.Length == 1
            && !string.Equals(subjects[0], nameIdentifiers[0], StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var rawId = subjects.Length == 1
            ? subjects[0]
            : nameIdentifiers.Length == 1
                ? nameIdentifiers[0]
                : null;

        return Guid.TryParse(rawId, out actorId) && actorId != Guid.Empty;
    }

    private static Guid? TryExtractBestEffortCallerId(ClaimsIdentity[] identities)
    {
        foreach (var identity in identities)
        {
            var raw = identity.Claims.FirstOrDefault(claim =>
                    IsClaimType(claim, ImpersonationSecurityConstants.SubjectClaimType) ||
                    IsClaimType(claim, ClaimTypes.NameIdentifier) ||
                    IsClaimType(claim, ImpersonationSecurityConstants.StudentIdClaimType) ||
                    IsClaimType(claim, ImpersonationSecurityConstants.RecruiterIdClaimType))
                ?.Value;

            if (Guid.TryParse(raw, out var parsed) && parsed != Guid.Empty)
            {
                return parsed;
            }
        }

        return null;
    }

    private static bool IsClaimType(Claim claim, string claimType) =>
        string.Equals(claim.Type, claimType, StringComparison.OrdinalIgnoreCase);
}
