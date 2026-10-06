using Compass.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Compass.Infrastructure.Persistence.Configurations;

public class ParticipantCapabilityConfiguration : IEntityTypeConfiguration<ParticipantCapability>
{
    public void Configure(EntityTypeBuilder<ParticipantCapability> builder)
    {
        builder.ToTable("ParticipantCapabilities");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.DocumentType).HasMaxLength(300);
        builder.Property(x => x.ProcessId).HasMaxLength(300);
        builder.Property(x => x.TransportProfile).HasMaxLength(200);
        builder.Property(x => x.EndpointUrl).HasMaxLength(2000);

        builder.HasIndex(x => new { x.ParticipantId, x.DocumentType, x.ProcessId, x.TransportProfile }).IsUnique();

        builder.HasOne(x => x.Certificate)
            .WithMany()
            .HasForeignKey(x => x.CertificateId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
