namespace InternHub.Web.Shell.Api;

public sealed record PagedList<T>(
    IReadOnlyList<T> Items,
    PaginationMetadata Pagination);
