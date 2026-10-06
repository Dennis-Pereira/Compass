using Compass.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Compass.Infrastructure.Persistence.Configurations;

public class MessageAttemptConfiguration : IEntityTypeConfiguration<MessageAttempt>
{
    public void Configure(EntityTypeBuilder<MessageAttempt> builder)
    {
        builder.ToTable("MessageAttempts");
        builder.HasKey(x => x.Id);

        builder.Property(x => x.EndpointUrl).HasMaxLength(2000);
        builder.Property(x => x.ErrorCode).HasMaxLength(200);
        builder.Property(x => x.ErrorMessage).HasMaxLength(4000);

        builder.HasIndex(x => new { x.MessageId, x.AttemptNumber }).IsUnique();
    }
}
