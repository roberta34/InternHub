namespace InternHub.Web.Shell.Api;

public readonly record struct ApiNoContent
{
    public static ApiNoContent Value { get; } = new();
}
