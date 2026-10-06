using Compass.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Compass.Infrastructure.Persistence.Configurations;

public class ParticipantIdentifierConfiguration : IEntityTypeConfiguration<ParticipantIdentifier>
{
    public void Configure(EntityTypeBuilder<ParticipantIdentifier> builder)
    {
        builder.ToTable("ParticipantIdentifiers");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Scheme).HasMaxLength(100);
        builder.Property(x => x.Value).HasMaxLength(250);

        builder.HasIndex(x => new { x.Scheme, x.Value }).IsUnique();
    }
}
