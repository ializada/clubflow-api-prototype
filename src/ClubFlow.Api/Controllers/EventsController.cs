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
[Authorize(Roles = DemoData.OrganizerRole + "," + DemoData.AttendeeRole)]
[Route("api/v1/events")]
public sealed class EventsController(ClubFlowDbContext database, TimeProvider clock) : ControllerBase
{
    private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;
    private long Now => clock.GetUtcNow().ToUnixTimeMilliseconds();

    [HttpGet]
    public async Task<IActionResult> GetAll(
        [FromQuery] int page = 1, [FromQuery] int perPage = 20, CancellationToken cancellationToken = default)
    {
        var events = VisibleEvents().OrderBy(item => item.StartTimeUtc).ThenBy(item => item.Id)
            .Select(EventData.Projection);
        return Ok(await events.ToPageAsync(page, perPage, "Events retrieved successfully.", cancellationToken));
    }

    [HttpGet("{id}")]
    public async Task<IActionResult> GetById(int id, CancellationToken cancellationToken) =>
        Ok(await ReadAsync(VisibleEvents(), id, "Event retrieved successfully.", cancellationToken));

    [HttpPost]
    [Authorize(Roles = DemoData.OrganizerRole)]
    public async Task<IActionResult> Create(EventRequest request, CancellationToken cancellationToken)
    {
        await using var transaction = await database.BeginAsync(cancellationToken);
        var item = new Event { OwnerId = UserId, Status = EventStatus.Draft };
        ApplyFields(item, request);
        await CheckDuplicateAsync(item, cancellationToken);
        database.Events.Add(item);
        await database.SaveChangesAsync(cancellationToken);
        var response = await ReadAsync(database.Events, item.Id, "Event draft created.", cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return CreatedAtAction(nameof(GetById), new { id = item.Id }, response);
    }

    [HttpPut("{id}")]
    [Authorize(Roles = DemoData.OrganizerRole)]
    public async Task<IActionResult> Update(int id, EventRequest request, CancellationToken cancellationToken)
    {
        await using var transaction = await database.BeginAsync(cancellationToken);
        var item = await FindOwnedAsync(id, cancellationToken);
        ApplyFields(item, request);
        if (item.Status == EventStatus.Published)
        {
            RequireFutureStart(item);
        }
        if (await database.Registrations.CountAsync(registration =>
                registration.EventId == id && registration.Status == RegistrationStatus.Active, cancellationToken)
            > item.Capacity)
        {
            throw ApiFailure.Conflict("CAPACITY_BELOW_REGISTRATIONS",
                "Capacity cannot be lower than the number of active registrations.");
        }
        if (await database.ChecklistItems.AnyAsync(entry => entry.EventId == id
                && entry.DueAtUtc > item.StartTimeUtc, cancellationToken))
        {
            throw ApiFailure.Conflict("CHECKLIST_DEADLINE_CONFLICT",
                "The event cannot start before an approved checklist deadline.");
        }
        await CheckDuplicateAsync(item, cancellationToken);
        await database.SaveChangesAsync(cancellationToken);
        var response = await ReadAsync(database.Events, id, "Event updated.", cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Ok(response);
    }

    [HttpPut("{id}/publish")]
    [Authorize(Roles = DemoData.OrganizerRole)]
    public async Task<IActionResult> Publish(int id, CancellationToken cancellationToken)
    {
        await using var transaction = await database.BeginAsync(cancellationToken);
        var item = await FindOwnedAsync(id, cancellationToken);
        if (item.Status == EventStatus.Draft)
        {
            RequireFutureStart(item);
            item.Status = EventStatus.Published;
            await database.SaveChangesAsync(cancellationToken);
        }
        var response = await ReadAsync(database.Events, id, "Event published.", cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Ok(response);
    }

    private IQueryable<Event> VisibleEvents()
    {
        var events = database.Events.AsNoTracking();
        return User.IsInRole(DemoData.OrganizerRole)
            ? events.Where(item => item.OwnerId == UserId)
            : events.Where(item => item.Status == EventStatus.Published && item.StartTimeUtc > Now);
    }

    private async Task<Event> FindOwnedAsync(int id, CancellationToken cancellationToken) =>
        await database.Events.SingleOrDefaultAsync(item => item.Id == id && item.OwnerId == UserId, cancellationToken)
        ?? throw ApiFailure.NotFound();

    private static async Task<ApiResponse<EventData>> ReadAsync(
        IQueryable<Event> events, int id, string message, CancellationToken cancellationToken)
    {
        var data = await events.Where(item => item.Id == id)
            .Select(EventData.Projection).SingleOrDefaultAsync(cancellationToken);
        return new ApiResponse<EventData>(message, data ?? throw ApiFailure.NotFound());
    }

    private async Task CheckDuplicateAsync(Event item, CancellationToken cancellationToken)
    {
        if (await database.Events.AnyAsync(other => other.Id != item.Id && other.OwnerId == item.OwnerId
            && other.NormalizedTitle == item.NormalizedTitle && other.NormalizedLocation == item.NormalizedLocation
            && other.StartTimeUtc == item.StartTimeUtc, cancellationToken))
        {
            throw ApiFailure.Conflict("DUPLICATE_EVENT", "You already have an event with this title, location, and start time.");
        }
    }

    private void RequireFutureStart(Event item)
    {
        if (item.StartTimeUtc <= Now)
        {
            throw ApiFailure.Validation("startTimeUtc", "The start time must be in the future.");
        }
    }

    private static void ApplyFields(Event item, EventRequest request)
    {
        item.Title = request.Title.Trim();
        if (item.Title.Length < 3)
        {
            throw ApiFailure.Validation("title", "Title must contain at least 3 characters after trimming.");
        }
        item.NormalizedTitle = item.Title.ToUpperInvariant();
        item.Description = request.Description.Trim();
        item.Location = request.Location.Trim();
        item.NormalizedLocation = item.Location.ToUpperInvariant();
        item.StartTimeUtc = request.StartTimeUtc!.Value.ToUnixTimeMilliseconds();
        item.EndTimeUtc = request.EndTimeUtc!.Value.ToUnixTimeMilliseconds();
        item.Capacity = request.Capacity!.Value;
        item.ExpectedAttendance = request.ExpectedAttendance;
    }
}
