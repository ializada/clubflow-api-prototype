namespace ClubFlow.Api.Models;

public sealed class Event
{
    public int Id { get; set; }
    public string OwnerId { get; init; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string NormalizedTitle { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Location { get; set; } = string.Empty;
    public string NormalizedLocation { get; set; } = string.Empty;
    public long StartTimeUtc { get; set; }
    public long EndTimeUtc { get; set; }
    public int Capacity { get; set; }
    public int ExpectedAttendance { get; set; }
    public EventStatus Status { get; set; }
    public ICollection<Registration> Registrations { get; } = new List<Registration>();
}
