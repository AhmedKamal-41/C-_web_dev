using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using TeamDesk.Api.Models;

namespace TeamDesk.Api.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<WorkRequest> WorkRequests => Set<WorkRequest>();
    public DbSet<DeskUser> Users => Set<DeskUser>();
    public DbSet<RequestEvent> RequestEvents => Set<RequestEvent>();

    // SQL Server datetime2 and SQLite timestamps do not retain DateTime.Kind.
    protected override void ConfigureConventions(ModelConfigurationBuilder configuration)
    {
        configuration.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();
    }

    protected override void OnModelCreating(ModelBuilder model)
    {
        var users = model.Entity<DeskUser>();
        users.Property(u => u.Email).HasMaxLength(254);
        users.Property(u => u.Name).HasMaxLength(100);
        users.Property(u => u.Role).HasMaxLength(20);
        users.HasIndex(u => u.Email).IsUnique();

        var requests = model.Entity<WorkRequest>();
        requests.Property(r => r.Priority).HasMaxLength(12).HasDefaultValue("Normal");
        requests.Property(r => r.Status).HasMaxLength(24);
        requests.Property(r => r.Version).HasDefaultValue(1).IsConcurrencyToken();
        requests.HasOne(r => r.Requester).WithMany().HasForeignKey(r => r.RequesterId).OnDelete(DeleteBehavior.Restrict);
        requests.HasOne(r => r.Owner).WithMany().HasForeignKey(r => r.OwnerId).OnDelete(DeleteBehavior.Restrict);
        requests.HasIndex(r => new { r.CreatedAtUtc, r.Id });
        requests.HasIndex(r => new { r.RequesterId, r.CreatedAtUtc, r.Id });
        requests.HasIndex(r => new { r.OwnerId, r.Status });
        requests.HasIndex(r => new { r.Status, r.DueAtUtc });
        requests.HasIndex(r => r.DecidedAtUtc);

        var history = model.Entity<RequestEvent>();
        history.Property(h => h.Action).HasMaxLength(24);
        history.Property(h => h.Status).HasMaxLength(24);
        history.Property(h => h.Note).HasMaxLength(1000);
        history.HasIndex(h => new { h.WorkRequestId, h.Id });
        history.HasOne(h => h.Actor).WithMany().HasForeignKey(h => h.ActorId).OnDelete(DeleteBehavior.Restrict);
        history.HasOne(h => h.WorkRequest).WithMany(r => r.Events)
            .HasForeignKey(h => h.WorkRequestId).OnDelete(DeleteBehavior.Restrict);
    }

    private sealed class UtcDateTimeConverter() : ValueConverter<DateTime, DateTime>(
        value => value, value => DateTime.SpecifyKind(value, DateTimeKind.Utc));
}
