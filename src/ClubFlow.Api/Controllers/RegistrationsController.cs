using System.Security.Claims;
using ClubFlow.Api.Data;
using ClubFlow.Api.Dtos;
using ClubFlow.Api.Models;
using ClubFlow.Api.Responses;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ClubFlow.Api.Controllers;

[ApiController]
[Authorize(Roles = DemoData.AttendeeRole)]
[Route("api/v1/registrations")]
public sealed class RegistrationsController(ClubFlowDbContext database, TimeProvider clock) : ControllerBase
{
    private string AttendeeId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;

    [HttpGet("me")]
    public async Task<IActionResult> GetMine(
        [FromQuery] int page = 1, [FromQuery] int perPage = 20, CancellationToken cancellationToken = default)
    {
        var items = database.Registrations.AsNoTracking().Where(item => item.AttendeeId == AttendeeId)
            .OrderByDescending(item => item.RegisteredAtUtc).ThenByDescending(item => item.Id)
            .Select(item => new RegistrationData(
                item.Id, item.Status, DateTimeOffset.FromUnixTimeMilliseconds(item.RegisteredAtUtc),
                item.CancelledAtUtc.HasValue ? DateTimeOffset.FromUnixTimeMilliseconds(item.CancelledAtUtc.Value) : null,
                new RegistrationEventData(item.EventId, item.Event.Title, item.Event.Location,
                    DateTimeOffset.FromUnixTimeMilliseconds(item.Event.StartTimeUtc),
                    DateTimeOffset.FromUnixTimeMilliseconds(item.Event.EndTimeUtc))));
        return Ok(await items.ToPageAsync(page, perPage, "Registrations retrieved successfully.", cancellationToken));
    }

    [HttpPost("/api/v1/events/{eventId}/registrations")]
    public async Task<IActionResult> Register(int eventId, CancellationToken cancellationToken)
    {
        await using var transaction = await database.BeginAsync(cancellationToken);
        var clubEvent = await database.Events.SingleOrDefaultAsync(item =>
            item.Id == eventId && item.Status == EventStatus.Published, cancellationToken)
            ?? throw ApiFailure.NotFound();
        var now = clock.GetUtcNow().ToUnixTimeMilliseconds();
        if (clubEvent.StartTimeUtc <= now)
        {
            throw ApiFailure.Conflict("REGISTRATION_CLOSED", "Registration closes when the event starts.");
        }

        var registration = await database.Registrations.SingleOrDefaultAsync(
            item => item.EventId == eventId && item.AttendeeId == AttendeeId, cancellationToken);
        if (registration?.Status == RegistrationStatus.Active)
        {
            throw ApiFailure.Conflict("ALREADY_REGISTERED", "You already have a seat at this event.");
        }
        var active = await database.Registrations.CountAsync(
            item => item.EventId == eventId && item.Status == RegistrationStatus.Active, cancellationToken);
        if (active >= clubEvent.Capacity)
        {
            throw ApiFailure.Conflict("EVENT_FULL", "This event has no seats left.");
        }

        var created = registration is null;
        if (registration is null)
        {
            registration = new Registration { Event = clubEvent, AttendeeId = AttendeeId };
            database.Registrations.Add(registration);
        }
        registration.Status = RegistrationStatus.Active;
        registration.RegisteredAtUtc = now;
        registration.CancelledAtUtc = null;
        await database.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        var response = new ApiResponse<RegistrationData>("Seat reserved.", RegistrationData.From(registration));
        return StatusCode(created ? StatusCodes.Status201Created : StatusCodes.Status200OK, response);
    }

    [HttpPut("{id}/cancel")]
    public async Task<IActionResult> Cancel(int id, CancellationToken cancellationToken)
    {
        await using var transaction = await database.BeginAsync(cancellationToken);
        var registration = await database.Registrations.Include(item => item.Event)
            .SingleOrDefaultAsync(item => item.Id == id && item.AttendeeId == AttendeeId, cancellationToken)
            ?? throw ApiFailure.NotFound();
        if (registration.Status == RegistrationStatus.Active)
        {
            var now = clock.GetUtcNow().ToUnixTimeMilliseconds();
            if (registration.Event.StartTimeUtc <= now)
            {
                throw ApiFailure.Conflict("CANCELLATION_CLOSED", "Cancellation closes when the event starts.");
            }
            registration.Status = RegistrationStatus.Cancelled;
            registration.CancelledAtUtc = now;
            await database.SaveChangesAsync(cancellationToken);
        }
        await transaction.CommitAsync(cancellationToken);
        return Ok(new ApiResponse<RegistrationData>("Registration cancelled.", RegistrationData.From(registration)));
    }
}
