using Microsoft.EntityFrameworkCore;
using NotificationsService.Domain;

namespace NotificationsService.Infrastructure.Persistence;

public class NotificationsDbContext(DbContextOptions<NotificationsDbContext> options) : DbContext(options)
{
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("notifications");

        modelBuilder.Entity<Notification>(e =>
        {
            e.ToTable("notifications");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedNever();
            e.Property(x => x.UserId).HasColumnName("user_id").IsRequired();
            e.Property(x => x.Type)
                .HasColumnName("type")
                .HasConversion<string>()
                .IsRequired();
            e.Property(x => x.Payload)
                .HasColumnName("payload")
                .HasColumnType("jsonb")
                .IsRequired();
            e.Property(x => x.CreatedAt)
                .HasColumnName("created_at")
                .ValueGeneratedOnAdd()
                .HasDefaultValueSql("now()");
        });

        modelBuilder.Entity<OutboxMessage>(e =>
        {
            e.ToTable("outbox_messages");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
            e.Property(x => x.EventId).HasColumnName("event_id").IsRequired();
            e.Property(x => x.EventType).HasColumnName("event_type").HasMaxLength(150).IsRequired();
            e.Property(x => x.EventVersion).HasColumnName("event_version").HasMaxLength(20).IsRequired();
            e.Property(x => x.RoutingKey).HasColumnName("routing_key").HasMaxLength(200).IsRequired();
            e.Property(x => x.PayloadJson).HasColumnName("payload_json").HasColumnType("jsonb").IsRequired();
            e.Property(x => x.TraceParent).HasColumnName("traceparent").HasMaxLength(200);
            e.Property(x => x.TraceState).HasColumnName("tracestate").HasMaxLength(512);
            e.Property(x => x.OccurredAtUtc).HasColumnName("occurred_at_utc").IsRequired();
            e.Property(x => x.CreatedAtUtc).HasColumnName("created_at_utc").IsRequired();
            e.Property(x => x.PublishedAtUtc).HasColumnName("published_at_utc");
            e.Property(x => x.PublishAttempts).HasColumnName("publish_attempts").IsRequired();
            e.Property(x => x.LastError).HasColumnName("last_error").HasMaxLength(1000);
            e.HasIndex(x => x.EventId).HasDatabaseName("ux_outbox_messages_event_id").IsUnique();
            e.HasIndex(x => x.PublishedAtUtc).HasDatabaseName("ix_outbox_messages_published_at_utc");
        });
    }
}
