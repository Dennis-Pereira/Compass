using Compass.Domain.Entities;
using Compass.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Compass.Tests;

public class CompassDbContextModelTests
{
    // Building the model never opens a connection, so no SQL Server instance is needed.
    private static IModel CreateModel()
    {
        var options = new DbContextOptionsBuilder<CompassDbContext>()
            .UseSqlServer("Server=unused;Database=unused")
            .Options;

        using var context = new CompassDbContext(options);
        return context.GetService<IDesignTimeModel>().Model;
    }

    [Theory]
    [InlineData(typeof(ClientApplication), "ClientApplications")]
    [InlineData(typeof(Participant), "Participants")]
    [InlineData(typeof(ParticipantIdentifier), "ParticipantIdentifiers")]
    [InlineData(typeof(ParticipantCapability), "ParticipantCapabilities")]
    [InlineData(typeof(Certificate), "Certificates")]
    [InlineData(typeof(Invoice), "Invoices")]
    [InlineData(typeof(Message), "Messages")]
    [InlineData(typeof(MessageAttempt), "MessageAttempts")]
    [InlineData(typeof(AuditEvent), "AuditEvents")]
    public void Model_ContainsEntity_MappedToTable(Type entityType, string tableName)
    {
        var entity = CreateModel().FindEntityType(entityType);

        Assert.NotNull(entity);
        Assert.Equal(tableName, entity.GetTableName());
    }

    [Fact]
    public void Model_ContainsOnlyTheAgreedEntities()
    {
        Assert.Equal(9, CreateModel().GetEntityTypes().Count());
    }

    [Theory]
    [InlineData(typeof(ClientApplication), new[] { nameof(ClientApplication.Code) })]
    [InlineData(typeof(Invoice), new[] { nameof(Invoice.ClientApplicationId), nameof(Invoice.ExternalInvoiceId) })]
    [InlineData(typeof(MessageAttempt), new[] { nameof(MessageAttempt.MessageId), nameof(MessageAttempt.AttemptNumber) })]
    [InlineData(typeof(ParticipantIdentifier), new[] { nameof(ParticipantIdentifier.Scheme), nameof(ParticipantIdentifier.Value) })]
    [InlineData(typeof(ParticipantCapability), new[]
    {
        nameof(ParticipantCapability.ParticipantId),
        nameof(ParticipantCapability.DocumentType),
        nameof(ParticipantCapability.ProcessId),
        nameof(ParticipantCapability.TransportProfile)
    })]
    public void Model_HasUniqueIndex(Type entityType, string[] properties)
    {
        var index = FindIndex(entityType, properties);

        Assert.NotNull(index);
        Assert.True(index.IsUnique);
    }

    [Fact]
    public void ParticipantIdentifier_ParticipantId_IsIndexed()
    {
        Assert.NotNull(FindIndex(typeof(ParticipantIdentifier), [nameof(ParticipantIdentifier.ParticipantId)]));
    }

    // Keeps the unique capability index within SQL Server's 1700-byte nonclustered key limit.
    [Theory]
    [InlineData(nameof(ParticipantCapability.DocumentType), 300)]
    [InlineData(nameof(ParticipantCapability.ProcessId), 300)]
    [InlineData(nameof(ParticipantCapability.TransportProfile), 200)]
    public void ParticipantCapability_HasMaxLength(string property, int maxLength)
    {
        var entity = CreateModel().FindEntityType(typeof(ParticipantCapability))!;

        Assert.Equal(maxLength, entity.FindProperty(property)!.GetMaxLength());
    }

    [Theory]
    [InlineData(nameof(Message.ProcessingToken))]
    [InlineData(nameof(Message.ProcessingStartedAt))]
    [InlineData(nameof(Message.ProcessingLeaseUntil))]
    public void Message_HasNullableProcessingLeaseProperty(string property)
    {
        var mapped = CreateModel().FindEntityType(typeof(Message))!.FindProperty(property);

        Assert.NotNull(mapped);
        Assert.True(mapped.IsNullable);
    }

    [Fact]
    public void Message_ProcessingToken_IsTheOnlyConcurrencyToken()
    {
        var tokens = CreateModel().GetEntityTypes().SelectMany(e => e.GetProperties()).Where(p => p.IsConcurrencyToken).ToList();

        var token = Assert.Single(tokens);
        Assert.Equal((typeof(Message), nameof(Message.ProcessingToken)), (token.DeclaringType.ClrType, token.Name));
    }

    [Fact]
    public void AddMessageProcessingLeaseMigration_OnlyAddsTheThreeMessageColumns()
    {
        var operations = new Compass.Infrastructure.Persistence.Migrations.AddMessageProcessingLease().UpOperations;

        var columns = operations.Select(o => Assert.IsType<Microsoft.EntityFrameworkCore.Migrations.Operations.AddColumnOperation>(o)).ToList();
        Assert.All(columns, c => Assert.Equal("Messages", c.Table));
        Assert.All(columns, c => Assert.True(c.IsNullable));
        Assert.Equal(
            [nameof(Message.ProcessingLeaseUntil), nameof(Message.ProcessingStartedAt), nameof(Message.ProcessingToken)],
            columns.Select(c => c.Name).Order());
    }

    private static IIndex? FindIndex(Type entityType, string[] properties) =>
        CreateModel().FindEntityType(entityType)!.GetIndexes()
            .SingleOrDefault(i => i.Properties.Select(p => p.Name).SequenceEqual(properties));
}
