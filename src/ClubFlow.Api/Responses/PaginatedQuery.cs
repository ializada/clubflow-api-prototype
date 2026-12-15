using Microsoft.EntityFrameworkCore;

namespace ClubFlow.Api.Responses;

public static class PaginatedQuery
{
    public static async Task<ApiResponse<T[]>> ToPageAsync<T>(this IQueryable<T> query,
        int page, int perPage, string message, CancellationToken cancellationToken)
    {
        if (page < 1 || perPage is < 1 or > 100)
        {
            throw new ApiFailure(StatusCodes.Status400BadRequest,
                new ApiError("INVALID_PAGINATION", "Page must be at least 1 and perPage must be between 1 and 100."));
        }

        var count = await query.CountAsync(cancellationToken);
        var offset = (long)(page - 1) * perPage;
        T[] items = offset >= count ? [] : await query.Skip((int)offset).Take(perPage).ToArrayAsync(cancellationToken);
        return new ApiResponse<T[]>(message, items) { Meta = new PaginationMeta(count, page, perPage) };
    }
}
