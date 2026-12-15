using ClubFlow.Api.Responses;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace ClubFlow.Api.Authentication;

public sealed class ValidateApiAntiforgery(IAntiforgery antiforgery) : IAsyncAuthorizationFilter
{
    public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
    {
        if (!await antiforgery.IsRequestValidAsync(context.HttpContext))
        {
            context.Result = new BadRequestObjectResult(new ApiErrorResponse(
                new ApiError("INVALID_CSRF_TOKEN", "Fetch a fresh request token and try again.")));
        }
    }
}
