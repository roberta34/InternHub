namespace InternHub.Web.Shell.Api;

public sealed record ApiResponseMetadata(
    string? AiProvider,
    bool? AiFallbackUsed,
    string? AiHistory)
{
    public static ApiResponseMetadata Empty { get; } = new(null, null, null);
}
