using AuditService.Domain;
using Microsoft.EntityFrameworkCore;

namespace AuditService.Infrastructure.Persistence;

public class AuditDbContext : DbContext
{
    public AuditDbContext(DbContextOptions<AuditDbContext> options)
        : base(options)
    {
    }

    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<ProcessedMessage> ProcessedMessages => Set<ProcessedMessage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("audit");

        modelBuilder.Entity<AuditLog>(entity =>
        {
            entity.ToTable("audit_logs");

            entity.HasKey(x => x.Id);

            entity.Property(x => x.Id)
                .HasColumnName("id")
                .ValueGeneratedNever();

            entity.Property(x => x.UserId)
                .HasColumnName("user_id")
                .IsRequired();

            entity.Property(x => x.Action)
                .HasColumnName("action")
                .HasMaxLength(150)
                .IsRequired();

            entity.Property(x => x.MetadataJson)
                .HasColumnName("metadata")
                .HasColumnType("jsonb")
                .IsRequired();

            entity.Property(x => x.ProcessedEventId)
                .HasColumnName("processed_event_id")
                .HasMaxLength(100)
                .IsRequired();

            entity.HasIndex(x => x.ProcessedEventId)
                .HasDatabaseName("ux_audit_logs_processed_event_id")
                .IsUnique();

            entity.Property(x => x.CreatedAt)
                .HasColumnName("created_at")
                .IsRequired();
        });

        modelBuilder.Entity<ProcessedMessage>(entity =>
        {
            entity.ToTable("processed_messages");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
            entity.Property(x => x.EventId).HasColumnName("event_id").IsRequired();
            entity.Property(x => x.EventType).HasColumnName("event_type").HasMaxLength(150).IsRequired();
            entity.Property(x => x.Consumer).HasColumnName("consumer").HasMaxLength(150).IsRequired();
            entity.Property(x => x.ProcessedAtUtc).HasColumnName("processed_at_utc").IsRequired();
            entity.HasIndex(x => new { x.EventId, x.Consumer })
                .HasDatabaseName("ux_processed_messages_event_id_consumer")
                .IsUnique();
        });
    }
}
