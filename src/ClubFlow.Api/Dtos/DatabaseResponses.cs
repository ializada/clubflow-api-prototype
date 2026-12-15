using ClubFlow.Api.Models;
using System.Linq.Expressions;

namespace ClubFlow.Api.Dtos;

public sealed record EventData(
    int Id, string Title, string Description, string Location, DateTimeOffset StartTimeUtc,
    DateTimeOffset EndTimeUtc, int Capacity, int ExpectedAttendance, EventStatus Status, int AvailableSeats)
{
    public static readonly Expression<Func<Event, EventData>> Projection = item => new EventData(
        item.Id, item.Title, item.Description, item.Location,
        DateTimeOffset.FromUnixTimeMilliseconds(item.StartTimeUtc),
        DateTimeOffset.FromUnixTimeMilliseconds(item.EndTimeUtc),
        item.Capacity, item.ExpectedAttendance, item.Status,
        item.Capacity - item.Registrations.Count(registration => registration.Status == RegistrationStatus.Active));
}

public sealed record RegistrationEventData(
    int Id, string Title, string Location, DateTimeOffset StartTimeUtc, DateTimeOffset EndTimeUtc);

public sealed record RegistrationData(
    int Id, RegistrationStatus Status, DateTimeOffset RegisteredAtUtc,
    DateTimeOffset? CancelledAtUtc, RegistrationEventData Event)
{
    public static RegistrationData From(Registration registration) => new(
        registration.Id, registration.Status, DateTimeOffset.FromUnixTimeMilliseconds(registration.RegisteredAtUtc),
        registration.CancelledAtUtc is long cancelledAt ? DateTimeOffset.FromUnixTimeMilliseconds(cancelledAt) : null,
        new RegistrationEventData(registration.EventId, registration.Event.Title, registration.Event.Location,
            DateTimeOffset.FromUnixTimeMilliseconds(registration.Event.StartTimeUtc),
            DateTimeOffset.FromUnixTimeMilliseconds(registration.Event.EndTimeUtc)));
}
