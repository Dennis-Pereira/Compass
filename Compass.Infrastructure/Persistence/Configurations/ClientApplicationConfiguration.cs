using Compass.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Compass.Infrastructure.Persistence.Configurations;

public class ClientApplicationConfiguration : IEntityTypeConfiguration<ClientApplication>
{
    public void Configure(EntityTypeBuilder<ClientApplication> builder)
    {
        builder.ToTable("ClientApplications");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Name).HasMaxLength(200);
        builder.Property(x => x.Code).HasMaxLength(100);

        builder.HasIndex(x => x.Code).IsUnique();

        builder.HasMany(x => x.Participants)
            .WithOne(x => x.ClientApplication)
            .HasForeignKey(x => x.ClientApplicationId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(x => x.Invoices)
            .WithOne(x => x.ClientApplication)
            .HasForeignKey(x => x.ClientApplicationId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
