using Compass.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Compass.Infrastructure.Persistence.Configurations;

public class MessageConfiguration : IEntityTypeConfiguration<Message>
{
    public void Configure(EntityTypeBuilder<Message> builder)
    {
        builder.ToTable("Messages");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.DbnMessageId).HasMaxLength(500);
        builder.Property(x => x.Direction).HasConversion<string>().HasMaxLength(50);
        builder.Property(x => x.Environment).HasConversion<string>().HasMaxLength(50);
        builder.Property(x => x.SenderParticipantIdentifier).HasMaxLength(500);
        builder.Property(x => x.ReceiverParticipantIdentifier).HasMaxLength(500);
        builder.Property(x => x.DocumentType).HasMaxLength(500);
        builder.Property(x => x.ProcessId).HasMaxLength(500);
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(50);
        builder.Property(x => x.SmpUrl).HasMaxLength(2000);
        builder.Property(x => x.As4Endpoint).HasMaxLength(2000);
        builder.Property(x => x.LastErrorCode).HasMaxLength(200);
        builder.Property(x => x.LastErrorMessage).HasMaxLength(4000);

        // A stale worker's save fails instead of overwriting a newer claim made after its lease expired.
        builder.Property(x => x.ProcessingToken).IsConcurrencyToken();

        builder.HasIndex(x => x.InvoiceId);
        builder.HasIndex(x => x.CorrelationId);
        builder.HasIndex(x => x.DbnMessageId).IsUnique().HasFilter("[DbnMessageId] IS NOT NULL");
        builder.HasIndex(x => new { x.Status, x.NextRetryAt });

        builder.HasMany(x => x.Attempts)
            .WithOne(x => x.Message)
            .HasForeignKey(x => x.MessageId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
