using ClubFlow.Api.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace ClubFlow.Api.Data;

public static class DemoData
{
    public const string OrganizerRole = "Organizer";
    public const string AttendeeRole = "Attendee";

    public const string OrganizerId = "demo-organizer";
    public const string AttendeeOneId = "demo-attendee-one";
    public const string AttendeeTwoId = "demo-attendee-two";

    public static async Task SeedAsync(IServiceProvider services, string password)
    {
        var roles = services.GetRequiredService<RoleManager<IdentityRole>>();
        foreach (var role in new[] { OrganizerRole, AttendeeRole })
        {
            if (!await roles.RoleExistsAsync(role))
            {
                EnsureSucceeded(await roles.CreateAsync(new IdentityRole(role)));
            }
        }

        var users = services.GetRequiredService<UserManager<IdentityUser>>();
        await AddUserAsync(users, OrganizerId, "organizer@example.test", OrganizerRole, password);
        await AddUserAsync(users, AttendeeOneId, "attendee1@example.test", AttendeeRole, password);
        await AddUserAsync(users, AttendeeTwoId, "attendee2@example.test", AttendeeRole, password);

        var database = services.GetRequiredService<ClubFlowDbContext>();
        var now = services.GetRequiredService<TimeProvider>().GetUtcNow();
        foreach (var (id, title, description, capacity) in new[]
        {
            (1, "Campus API Design Workshop", "Design and review a small REST API with the Programming Club.", 25),
            (2, "Hands-on Robotics Lab", "Build and test a small robot in the university makerspace.", 1)
        })
        {
            if (await database.Events.AnyAsync(item => item.Id == id))
            {
                continue;
            }

            var location = id == 1 ? "Engineering Lab 204" : "Student Makerspace";
            var clubEvent = new Event
            {
                Id = id,
                OwnerId = OrganizerId,
                Title = title,
                NormalizedTitle = title.ToUpperInvariant(),
                Description = description,
                Location = location,
                NormalizedLocation = location.ToUpperInvariant(),
                StartTimeUtc = now.AddDays(id + 6).ToUnixTimeMilliseconds(),
                EndTimeUtc = now.AddDays(id + 6).AddHours(2).ToUnixTimeMilliseconds(),
                Capacity = capacity,
                Status = EventStatus.Published
            };
            database.Events.Add(clubEvent);
            if (id == 2)
            {
                database.Registrations.Add(new Registration
                {
                    Event = clubEvent,
                    AttendeeId = AttendeeOneId,
                    Status = RegistrationStatus.Active,
                    RegisteredAtUtc = now.ToUnixTimeMilliseconds()
                });
            }
            await database.SaveChangesAsync();
        }
    }

    private static async Task AddUserAsync(
        UserManager<IdentityUser> users, string id, string email, string role, string password)
    {
        var user = await users.FindByIdAsync(id);
        if (user is null)
        {
            user = new IdentityUser { Id = id, UserName = email, Email = email };
            EnsureSucceeded(await users.CreateAsync(user, password));
        }
        if (!await users.IsInRoleAsync(user, role))
        {
            EnsureSucceeded(await users.AddToRoleAsync(user, role));
        }
    }

    private static void EnsureSucceeded(IdentityResult result)
    {
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(string.Join(" ", result.Errors.Select(error => error.Description)));
        }
    }
}
