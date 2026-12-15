namespace ClubFlow.Api.Models;

public enum RegistrationStatus
{
    Active,
    Cancelled
}

public sealed class Registration
{
    public int Id { get; set; }
    public int EventId { get; init; }
    public Event Event { get; init; } = null!;
    public string AttendeeId { get; init; } = string.Empty;
    public RegistrationStatus Status { get; set; }
    public long RegisteredAtUtc { get; set; }
    public long? CancelledAtUtc { get; set; }
}
