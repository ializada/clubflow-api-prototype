using Prometheus;

namespace ClubFlow.Api.Responses;

public sealed class ApiMetricsMiddleware(RequestDelegate next)
{
    internal static readonly Counter CapacityRejections = Metrics.CreateCounter(
        "clubflow_registration_capacity_rejections_total", "Registration requests rejected because an event was full.");

    internal static readonly Counter AiChecklistFallbacks = Metrics.CreateCounter(
        "clubflow_ai_checklist_fallbacks_total", "Checklist draft and revision requests that require manual fallback.");

    private static readonly Counter Requests = Metrics.CreateCounter(
        "clubflow_api_requests_total", "Completed requests to ClubFlow API routes.");

    private static readonly Counter ServerErrors = Metrics.CreateCounter(
        "clubflow_api_server_errors_total", "ClubFlow API requests that returned HTTP 5xx.");

    // Register zero-valued series when the request pipeline starts, including before the first API request.
    static ApiMetricsMiddleware()
    {
    }

    public async Task InvokeAsync(HttpContext context)
    {
        await next(context);
        if (context.Request.Path.StartsWithSegments("/api/v1", StringComparison.OrdinalIgnoreCase))
        {
            Requests.Inc();
            if (context.Response.StatusCode >= 500)
            {
                ServerErrors.Inc();
            }
        }
    }
}
