namespace ClubFlow.Api.Responses;

public sealed class ApiFailure(int status, ApiError error) : Exception(error.Message)
{
    public int Status { get; } = status;
    public ApiError Error { get; } = error;

    public static ApiFailure NotFound() =>
        new(StatusCodes.Status404NotFound, new ApiError("NOT_FOUND", "The resource was not found."));

    public static ApiFailure Conflict(string code, string message) =>
        new(StatusCodes.Status409Conflict, new ApiError(code, message));

    public static ApiFailure Validation(string field, string message) =>
        new(StatusCodes.Status400BadRequest, new ApiError("VALIDATION_ERROR",
            "The request contains invalid or missing fields.", [new ValidationErrorDetail(field, message)]));
}
