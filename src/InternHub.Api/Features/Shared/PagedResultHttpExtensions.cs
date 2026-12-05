using System.Globalization;

namespace InternHub.Api.Features.Shared;

public static class PagedResultHttpExtensions
{
    public const string TotalCountHeader = "X-Total-Count";

    // The body stays a plain JSON array, as in the unpaged response; the total
    // number of items across all pages travels in the X-Total-Count header.
    public static IResult ToPagedOk<T>(this PagedResult<T> result, HttpResponse response)
    {
        response.Headers[TotalCountHeader] = result.TotalCount.ToString(
            CultureInfo.InvariantCulture);

        return Results.Ok(result.Items);
    }
}
