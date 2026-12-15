using System.Text.Json;
using ClubFlow.Api.Dtos;
using ClubFlow.Api.Responses;

namespace ClubFlow.Api.Ai;

public sealed class ChecklistSuggestions(IChecklistProvider provider, ILogger<ChecklistSuggestions> logger)
{
    public async Task<ChecklistEntry[]> GetAsync(ChecklistPrompt prompt, CancellationToken cancellationToken)
    {
        var reason = "invalid or unavailable output";
        try
        {
            var output = await provider.GenerateAsync(prompt, cancellationToken);
            if (output is { Length: > 0 and <= 16384 })
            {
                return Parse(output, prompt.StartTimeUtc);
            }
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested
            && exception is JsonException or HttpRequestException or OperationCanceledException)
        {
            reason = exception.GetType().Name;
        }

        cancellationToken.ThrowIfCancellationRequested();
        logger.LogWarning("Checklist AI fell back to manual editing ({Reason}).", reason);
        throw new ApiFailure(StatusCodes.Status503ServiceUnavailable, new ApiError("AI_UNAVAILABLE",
            "Checklist suggestions are temporarily unavailable. You can edit and save your checklist manually."));
    }

    private static ChecklistEntry[] Parse(string output, DateTimeOffset eventStart)
    {
        using var document = JsonDocument.Parse(output);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("items", out var items)
            || items.ValueKind != JsonValueKind.Array || items.GetArrayLength() is < 1 or > 15)
        {
            throw new JsonException("Expected 1 to 15 checklist items.");
        }

        return items.EnumerateArray().Select(item =>
        {
            if (item.ValueKind != JsonValueKind.Object || !item.TryGetProperty("text", out var textValue)
                || textValue.ValueKind != JsonValueKind.String || textValue.GetString()?.Trim() is not { Length: > 0 and <= 200 } text)
            {
                throw new JsonException("Invalid checklist item text.");
            }

            DateTimeOffset? deadline = null;
            if (item.TryGetProperty("dueAtUtc", out var date) && date.ValueKind != JsonValueKind.Null)
            {
                if (date.ValueKind != JsonValueKind.String || date.GetString() is not { Length: >= 17 } timestamp
                    || !(timestamp.EndsWith('Z') || timestamp[^6] is '+' or '-')
                    || !date.TryGetDateTimeOffset(out var instant) || instant > eventStart)
                {
                    throw new JsonException("Invalid checklist deadline.");
                }
                deadline = instant.ToUniversalTime();
            }

            return new ChecklistEntry(text, deadline);
        }).ToArray();
    }
}
