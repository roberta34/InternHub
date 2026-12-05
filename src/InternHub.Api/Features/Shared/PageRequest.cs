namespace InternHub.Api.Features.Shared;

// Optional paging for list endpoints. An endpoint that receives neither page nor
// pageSize keeps its unpaged response; a missing value falls back to its default.
public sealed record PageRequest
{
    public const int DefaultPage = 1;
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 100;

    private PageRequest(int page, int pageSize)
    {
        Page = page;
        PageSize = pageSize;
    }

    public int Page { get; }
    public int PageSize { get; }
    public int Skip => (Page - 1) * PageSize;

    public static Result<PageRequest> Create(int? page, int? pageSize)
    {
        var resolvedPage = page ?? DefaultPage;
        var resolvedPageSize = pageSize ?? DefaultPageSize;

        if (resolvedPage < 1)
        {
            return Result<PageRequest>.Validation("Page must be greater than or equal to 1.");
        }

        if (resolvedPageSize < 1 || resolvedPageSize > MaxPageSize)
        {
            return Result<PageRequest>.Validation(
                $"Page size must be between 1 and {MaxPageSize}.");
        }

        return Result<PageRequest>.Success(new PageRequest(resolvedPage, resolvedPageSize));
    }
}
