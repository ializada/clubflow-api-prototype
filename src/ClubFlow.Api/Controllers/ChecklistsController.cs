using System.Security.Claims;
using ClubFlow.Api.Ai;
using ClubFlow.Api.Data;
using ClubFlow.Api.Dtos;
using ClubFlow.Api.Models;
using ClubFlow.Api.Responses;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace ClubFlow.Api.Controllers;

[ApiController]
[Authorize(Roles = DemoData.OrganizerRole)]
[Route("api/v1/events/{eventId}/checklist")]
public sealed class ChecklistsController(ClubFlowDbContext database, ChecklistSuggestions suggestions) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get(int eventId, CancellationToken cancellationToken)
    {
        await LoadOwnedEventAsync(eventId, cancellationToken);
        var items = await database.ChecklistItems.AsNoTracking().Where(item => item.EventId == eventId)
            .OrderBy(item => item.Position)
            .Select(item => new ChecklistEntry(item.Text,
                item.DueAtUtc.HasValue ? DateTimeOffset.FromUnixTimeMilliseconds(item.DueAtUtc.Value) : null))
            .ToArrayAsync(cancellationToken);
        return Ok(new ApiResponse<object>("Checklist retrieved.", new { items }));
    }

    [HttpPut]
    public async Task<IActionResult> Save(int eventId, ChecklistRequest request, CancellationToken cancellationToken)
    {
        await using var transaction = await database.BeginAsync(cancellationToken);
        var clubEvent = await LoadOwnedEventAsync(eventId, cancellationToken);
        var items = ReadEntries(request, clubEvent);

        await database.ChecklistItems.Where(item => item.EventId == eventId).ExecuteDeleteAsync(cancellationToken);
        database.ChecklistItems.AddRange(items.Select((item, index) => new ChecklistItem
        {
            EventId = eventId,
            Position = index + 1,
            Text = item.Text,
            DueAtUtc = item.DueAtUtc?.ToUnixTimeMilliseconds()
        }));
        await database.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Ok(new ApiResponse<object>("Checklist saved.", new { items }));
    }

    [HttpPost("draft")]
    public async Task<IActionResult> Draft(int eventId, CancellationToken cancellationToken)
    {
        var clubEvent = await LoadOwnedEventAsync(eventId, cancellationToken);
        var items = await suggestions.GetAsync(CreatePrompt(clubEvent, null, null), cancellationToken);
        return Ok(new ApiResponse<object>("Checklist drafted.", new { items }));
    }

    [HttpPost("revise")]
    public async Task<IActionResult> Revise(int eventId, ChecklistRevisionRequest request, CancellationToken cancellationToken)
    {
        var clubEvent = await LoadOwnedEventAsync(eventId, cancellationToken);
        var current = ReadEntries(request, clubEvent);
        var items = await suggestions.GetAsync(CreatePrompt(clubEvent, current, request.Instruction.Trim()), cancellationToken);
        return Ok(new ApiResponse<object>("Checklist revised.", new { items }));
    }

    private static ChecklistPrompt CreatePrompt(Event clubEvent, ChecklistEntry[]? current, string? instruction) =>
        new(clubEvent.Title, clubEvent.Description, clubEvent.Location,
            DateTimeOffset.FromUnixTimeMilliseconds(clubEvent.StartTimeUtc),
            DateTimeOffset.FromUnixTimeMilliseconds(clubEvent.EndTimeUtc), current, instruction);

    private static ChecklistEntry[] ReadEntries(ChecklistRequest request, Event clubEvent)
    {
        var items = request.Items.Select(item => new ChecklistEntry(item!.Text.Trim(),
            item.DueAtUtc is { } due ? DateTimeOffset.FromUnixTimeMilliseconds(due.ToUnixTimeMilliseconds()) : null))
            .ToArray();
        for (var index = 0; index < items.Length; index++)
        {
            if (items[index].DueAtUtc?.ToUnixTimeMilliseconds() > clubEvent.StartTimeUtc)
            {
                throw ApiFailure.Validation($"items[{index}].dueAtUtc", "The deadline must be at or before the event start.");
            }
        }

        return items;
    }

    private async Task<Event> LoadOwnedEventAsync(int id, CancellationToken cancellationToken)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        return await database.Events.AsNoTracking().SingleOrDefaultAsync(item => item.Id == id && item.OwnerId == userId,
            cancellationToken) ?? throw ApiFailure.NotFound();
    }
}
