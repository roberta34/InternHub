namespace InternHub.Web.Shell.Authentication;

public sealed record StoredAccessToken(
    string AccessToken,
    string TokenType,
    DateTimeOffset ExpiresAt);
