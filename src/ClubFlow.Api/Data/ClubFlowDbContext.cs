using ClubFlow.Api.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace ClubFlow.Api.Data;

public sealed class ClubFlowDbContext(DbContextOptions<ClubFlowDbContext> options)
    : IdentityDbContext<IdentityUser>(options)
{
    public DbSet<Event> Events => Set<Event>();
    public DbSet<Registration> Registrations => Set<Registration>();
    public DbSet<ChecklistItem> ChecklistItems => Set<ChecklistItem>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        var events = builder.Entity<Event>();
        events.ToTable("Events", table =>
        {
            table.HasCheckConstraint("CK_Events_Times", "EndTimeUtc > StartTimeUtc");
            table.HasCheckConstraint("CK_Events_Capacity", "Capacity > 0 AND ExpectedAttendance >= 0");
            table.HasCheckConstraint("CK_Events_Status", "Status IN ('Draft', 'Published')");
        });
        events.Property(item => item.Status).HasConversion<string>();
        events.HasOne<IdentityUser>().WithMany().HasForeignKey(item => item.OwnerId)
            .OnDelete(DeleteBehavior.Restrict);
        events.HasIndex(item => new { item.OwnerId, item.NormalizedTitle, item.NormalizedLocation, item.StartTimeUtc })
            .IsUnique();
        events.HasIndex(item => new { item.Status, item.StartTimeUtc });

        var registrations = builder.Entity<Registration>();
        registrations.ToTable("Registrations", table =>
            table.HasCheckConstraint("CK_Registrations_Status",
                "(Status = 'Active' AND CancelledAtUtc IS NULL) OR (Status = 'Cancelled' AND CancelledAtUtc IS NOT NULL)"));
        registrations.Property(item => item.Status).HasConversion<string>();
        registrations.HasOne(item => item.Event).WithMany(item => item.Registrations)
            .HasForeignKey(item => item.EventId).OnDelete(DeleteBehavior.Restrict);
        registrations.HasOne<IdentityUser>().WithMany().HasForeignKey(item => item.AttendeeId)
            .OnDelete(DeleteBehavior.Restrict);
        registrations.HasIndex(item => new { item.EventId, item.AttendeeId }).IsUnique();
        registrations.HasIndex(item => new { item.EventId, item.Status });
        registrations.HasIndex(item => item.AttendeeId);

        var checklist = builder.Entity<ChecklistItem>();
        checklist.ToTable("ChecklistItems", table =>
        {
            table.HasCheckConstraint("CK_ChecklistItems_Position", "Position BETWEEN 1 AND 15");
            table.HasCheckConstraint("CK_ChecklistItems_Text", "length(trim(Text)) BETWEEN 1 AND 200");
        });
        checklist.HasOne<Event>().WithMany().HasForeignKey(item => item.EventId);
        checklist.HasIndex(item => new { item.EventId, item.Position }).IsUnique();
    }
}
