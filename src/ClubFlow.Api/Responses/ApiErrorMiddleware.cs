using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace ClubFlow.Api.Responses;

public sealed class ApiErrorMiddleware(RequestDelegate next, ILogger<ApiErrorMiddleware> logger)
{
    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await next(context);
        }
        catch (ApiFailure failure) when (!context.Response.HasStarted)
        {
            if (failure.Error.Code == "EVENT_FULL")
            {
                ApiMetricsMiddleware.CapacityRejections.Inc();
            }
            else if (failure.Error.Code == "AI_UNAVAILABLE")
            {
                ApiMetricsMiddleware.AiChecklistFallbacks.Inc();
            }
            await WriteAsync(context, failure.Status, failure.Error);
        }
        catch (Exception exception) when (!context.Response.HasStarted && IsSqliteBusy(exception))
        {
            await WriteAsync(context, StatusCodes.Status503ServiceUnavailable,
                new ApiError("DATABASE_BUSY", "The database is temporarily busy. Please try again."));
        }
        catch (Exception exception) when (!context.Response.HasStarted && !context.RequestAborted.IsCancellationRequested)
        {
            logger.LogError(exception, "Unhandled API failure.");
            await WriteAsync(context, StatusCodes.Status500InternalServerError,
                new ApiError("INTERNAL_ERROR", "The request could not be completed."));
        }
    }

    private static bool IsSqliteBusy(Exception exception) =>
        exception is SqliteException { SqliteErrorCode: 5 or 6 }
        || exception is DbUpdateException { InnerException: SqliteException { SqliteErrorCode: 5 or 6 } };

    private static Task WriteAsync(HttpContext context, int status, ApiError error)
    {
        context.Response.StatusCode = status;
        return context.Response.WriteAsJsonAsync(new ApiErrorResponse(error), context.RequestAborted);
    }
}
