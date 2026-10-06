using Compass.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Compass.Infrastructure.Persistence.Configurations;

public class CertificateConfiguration : IEntityTypeConfiguration<Certificate>
{
    public void Configure(EntityTypeBuilder<Certificate> builder)
    {
        builder.ToTable("Certificates");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.Name).HasMaxLength(200);
        builder.Property(x => x.Environment).HasConversion<string>().HasMaxLength(50);
        builder.Property(x => x.Thumbprint).HasMaxLength(200);
        builder.Property(x => x.Subject).HasMaxLength(1000);
        builder.Property(x => x.Issuer).HasMaxLength(1000);
        builder.Property(x => x.SerialNumber).HasMaxLength(200);
        builder.Property(x => x.StoreReference).HasMaxLength(1000);
    }
}
