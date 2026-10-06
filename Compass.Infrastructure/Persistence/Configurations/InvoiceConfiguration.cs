using Compass.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Compass.Infrastructure.Persistence.Configurations;

public class InvoiceConfiguration : IEntityTypeConfiguration<Invoice>
{
    public void Configure(EntityTypeBuilder<Invoice> builder)
    {
        builder.ToTable("Invoices");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.ExternalInvoiceId).HasMaxLength(200);
        builder.Property(x => x.InvoiceNumber).HasMaxLength(200);
        builder.Property(x => x.ReceiverIdentifierScheme).HasMaxLength(100);
        builder.Property(x => x.ReceiverIdentifierValue).HasMaxLength(250);
        builder.Property(x => x.Direction).HasConversion<string>().HasMaxLength(50);
        builder.Property(x => x.Status).HasConversion<string>().HasMaxLength(50);
        builder.Property(x => x.Currency).HasMaxLength(3);
        builder.Property(x => x.TotalAmount).HasPrecision(18, 2);
        builder.Property(x => x.RequestPayloadJson).HasColumnType("nvarchar(max)");

        builder.HasIndex(x => new { x.ClientApplicationId, x.ExternalInvoiceId }).IsUnique();
        builder.HasIndex(x => x.SenderParticipantId);

        builder.HasOne(x => x.SenderParticipant)
            .WithMany()
            .HasForeignKey(x => x.SenderParticipantId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(x => x.Messages)
            .WithOne(x => x.Invoice)
            .HasForeignKey(x => x.InvoiceId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
