namespace InternHub.Web.Shell.Api;

public sealed record PaginationMetadata(int Page, int PageSize, int TotalCount)
{
    public int TotalPages => TotalCount == 0
        ? 0
        : (int)Math.Ceiling((double)TotalCount / PageSize);
}
