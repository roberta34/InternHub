using InternHub.Api.Domain.Auth;
using Microsoft.AspNetCore.Authentication.BearerToken;
using Microsoft.AspNetCore.Identity;

namespace InternHub.Api.Infrastructure.Auth;

internal static class IdentityBearerTokenValidation
{
    private const string BearerPrefix = "Bearer ";

    public static async Task ValidateAsync(MessageReceivedContext context)
    {
        var authorization = context.Request.Headers.Authorization.ToString();
        if (!authorization.StartsWith(BearerPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var token = authorization[BearerPrefix.Length..];
        var ticket = context.Options.BearerTokenProtector.Unprotect(token);
        var now = (context.Options.TimeProvider ?? TimeProvider.System).GetUtcNow();
        if (ticket?.Properties.ExpiresUtc is not { } expiration || expiration <= now)
        {
            context.Fail("The bearer token is invalid or expired.");
            return;
        }

        var users = context.HttpContext.RequestServices.GetRequiredService<UserManager<ApplicationUser>>();
        var claimTypes = users.Options.ClaimsIdentity;
        var accountIds = ticket.Principal.FindAll(claimTypes.UserIdClaimType).Take(2).ToArray();
        var stamps = ticket.Principal.FindAll(claimTypes.SecurityStampClaimType).Take(2).ToArray();
        if (accountIds.Length != 1 || !Guid.TryParse(accountIds[0].Value, out var accountId) ||
            accountId == Guid.Empty || stamps.Length != 1 || string.IsNullOrWhiteSpace(stamps[0].Value))
        {
            context.Fail("The bearer account credentials are invalid.");
            return;
        }

        var cancellationToken = context.HttpContext.RequestAborted;
        cancellationToken.ThrowIfCancellationRequested();
        var account = await users.FindByIdAsync(accountId.ToString("D"));
        if (account is null || !string.Equals(
                stamps[0].Value, await users.GetSecurityStampAsync(account), StringComparison.Ordinal))
        {
            context.Fail("The bearer account credentials are invalid.");
        }

        cancellationToken.ThrowIfCancellationRequested();
    }
}
