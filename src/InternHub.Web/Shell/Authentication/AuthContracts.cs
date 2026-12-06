namespace InternHub.Web.Shell.Authentication;

public sealed record LoginRequest(string? Email, string? Password);

public sealed record LoginResponse(
    string TokenType,
    string AccessToken,
    int ExpiresIn,
    string? RefreshToken);

public sealed record RegisterStudentRequest(
    string? FullName,
    string? Email,
    string? Password);

public sealed record RegisterStudentResponse(
    Guid AccountId,
    Guid StudentId,
    string Email,
    string Role);

public sealed record CurrentUserResponse(
    Guid AccountId,
    string Role,
    Guid? StudentId,
    Guid? RecruiterId,
    string? FullName,
    string? Email);
