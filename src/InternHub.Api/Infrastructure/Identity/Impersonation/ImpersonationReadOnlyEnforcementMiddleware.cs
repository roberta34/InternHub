using System.Security.Claims;
using InternHub.Api.Features.Shared;
using InternHub.Api.Features.SupportImpersonation.Domain;
using InternHub.Api.Features.SupportImpersonation.Security;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Logging;

namespace InternHub.Api.Infrastructure.Identity.Impersonation;

/// <summary>
/// Application-wide read-only enforcement middleware for active support impersonation sessions.
/// Blocks non-read-only HTTP operations across ordinary application endpoints whenever the
/// authenticated administrator has an active impersonation session, without mutating HttpContext.User.
/// </summary>
public sealed class ImpersonationReadOnlyEnforcementMiddleware(
    RequestDelegate next,
    IImpersonationActorGuard actorGuard,
    TimeProvider timeProvider,
    ILogger<ImpersonationReadOnlyEnforcementMiddleware> logger)
{
    private const string EnforcedItemKey = "InternHub.SupportImpersonation.ReadOnlyEnforced";
    private const string ImpersonationRoutePrefix = "/api/v1/support/impersonation";

    public async Task InvokeAsync(HttpContext context)
    {
        if (context.Items.ContainsKey(EnforcedItemKey))
        {
            await next(context);
            return;
        }

        context.Items[EnforcedItemKey] = true;

        if (IsReadOnlyHttpMethod(context.Request.Method)
            || IsSupportImpersonationRoute(context.Request.Path))
        {
            await next(context);
            return;
        }

        var principal = await ResolvePrincipalReadOnlyAsync(context);
        if (principal is null)
        {
            await next(context);
            return;
        }

        var actor = actorGuard.ResolveAuthenticatedAdmin(principal);
        if (actor.Status != ImpersonationActorStatus.Authorized || actor.ActorId is null)
        {
            await next(context);
            return;
        }

        var sessionStore = context.RequestServices.GetRequiredService<IImpersonationSessionStore>();
        var activeSession = await sessionStore.FindActiveByActorIdAsync(
            actor.ActorId.Value,
            context.RequestAborted);

        if (activeSession is null)
        {
            await next(context);
            return;
        }

        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        var validator = context.RequestServices.GetRequiredService<ImpersonationSessionValidator>();
        var expiryResult = await validator.TransitionIfExpiredAsync(
            activeSession,
            nowUtc,
            context.RequestAborted);

        if (expiryResult.Status != ResultStatus.Success)
        {
            logger.LogError(
                "Blocked write operation because expiration audit persistence failed for impersonation session {SessionId} and actor {ActorId}.",
                activeSession.Id,
                activeSession.ActorId);

            await WriteAuditUnavailableProblemAsync(
                context,
                expiryResult.Error
                ?? "Write operation was blocked because impersonation session expiration could not be audited.");
            return;
        }

        activeSession = expiryResult.Value!;

        if (!activeSession.IsActiveAt(nowUtc))
        {
            await next(context);
            return;
        }

        var method = SanitizeSegment(context.Request.Method, 16);
        var path = SanitizeSegment(context.Request.Path.Value, 160);
        var denialReason =
            $"Write operation '{method}' on '{path}' is forbidden during active read-only impersonation.";

        try
        {
            var auditStore = context.RequestServices.GetRequiredService<IImpersonationAuditStore>();
            await auditStore.AppendAsync(
                ImpersonationAuditRecord.Create(
                    activeSession.ActorId,
                    activeSession.SubjectId,
                    activeSession.Id,
                    ImpersonationAuditActions.WriteOperationDenied,
                    denialReason,
                    ImpersonationAuditOutcome.Denied,
                    nowUtc),
                context.RequestAborted);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogError(
                exception,
                "Blocked write operation {HttpMethod} during active impersonation session {SessionId} for actor {ActorId}, but failed to persist the required denial audit event.",
                method,
                activeSession.Id,
                activeSession.ActorId);

            await WriteAuditUnavailableProblemAsync(
                context,
                "Write operation was blocked during active impersonation, but the required audit record could not be persisted.");
            return;
        }

        logger.LogWarning(
            "Blocked write operation {HttpMethod} during active read-only impersonation session {SessionId} for actor {ActorId} and subject {SubjectId}.",
            method,
            activeSession.Id,
            activeSession.ActorId,
            activeSession.SubjectId);

        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        await context.Response.WriteAsJsonAsync(
            "Write operations are forbidden while an impersonation session is active.",
            context.RequestAborted);
    }

    private static Task WriteAuditUnavailableProblemAsync(HttpContext context, string detail)
    {
        context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        return context.Response.WriteAsJsonAsync(
            new
            {
                status = StatusCodes.Status503ServiceUnavailable,
                title = "Service Unavailable",
                detail
            },
            context.RequestAborted);
    }

    private static async Task<ClaimsPrincipal?> ResolvePrincipalReadOnlyAsync(HttpContext context)
    {
        if (context.User?.Identity?.IsAuthenticated == true)
        {
            return context.User;
        }

        var authenticateResult = await context.AuthenticateAsync();
        if (!authenticateResult.Succeeded || authenticateResult.Principal is null)
        {
            return null;
        }

        return authenticateResult.Principal;
    }

    private static bool IsReadOnlyHttpMethod(string? method)
    {
        if (string.IsNullOrWhiteSpace(method))
        {
            return false;
        }

        return HttpMethods.IsGet(method)
            || HttpMethods.IsHead(method)
            || HttpMethods.IsOptions(method);
    }

    private static bool IsSupportImpersonationRoute(PathString path) =>
        path.StartsWithSegments(ImpersonationRoutePrefix, StringComparison.OrdinalIgnoreCase);

    private static string SanitizeSegment(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return "/";
        }

        var cleaned = new string(
            value.Trim()
                .Select(ch => char.IsControl(ch) ? ' ' : ch)
                .ToArray());

        return cleaned.Length <= maxLength ? cleaned : cleaned[..maxLength];
    }
}
