namespace ClubFlow.Api.Models;

public sealed class ChecklistItem
{
    public int Id { get; set; }
    public int EventId { get; init; }
    public int Position { get; init; }
    public string Text { get; init; } = string.Empty;
    public long? DueAtUtc { get; init; }
}
