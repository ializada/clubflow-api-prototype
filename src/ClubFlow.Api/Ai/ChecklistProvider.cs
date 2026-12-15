using ClubFlow.Api.Dtos;

namespace ClubFlow.Api.Ai;

public sealed record ChecklistPrompt(
    string Title, string Description, string Location, DateTimeOffset StartTimeUtc, DateTimeOffset EndTimeUtc,
    ChecklistEntry[]? CurrentItems, string? Instruction);

public interface IChecklistProvider
{
    Task<string?> GenerateAsync(ChecklistPrompt prompt, CancellationToken cancellationToken);
}
