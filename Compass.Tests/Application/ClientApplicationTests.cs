using Compass.Application.ClientApplications.Commands;
using Compass.Application.ClientApplications.Models;
using Compass.Application.ClientApplications.Queries;
using Compass.Application.ClientApplications.Validators;
using Compass.Application.Exceptions;
using Microsoft.Extensions.Logging.Abstractions;

namespace Compass.Tests.Application;

public class ClientApplicationTests
{
    private readonly FakeClientApplicationRepository _repository = new();

    private CreateClientApplicationCommandHandler CreateHandler() => new(_repository, NullLogger<CreateClientApplicationCommandHandler>.Instance);

    [Fact]
    public async Task Create_ValidRequest_CreatesActiveTrimmedApplication()
    {
        var result = await CreateHandler().Handle(new CreateClientApplicationCommand("  Invoice Platform ", " INVOICE_PLATFORM "), default);

        var saved = Assert.Single(_repository.Items);
        Assert.Equal(1, _repository.SaveCount);
        Assert.Equal(saved.Id, result.Id);
        Assert.NotEqual(Guid.Empty, result.Id);
        Assert.Equal("Invoice Platform", result.Name);
        Assert.Equal("INVOICE_PLATFORM", result.Code);
        Assert.True(result.IsActive);
        Assert.Equal(TimeSpan.Zero, result.CreatedAt.Offset);
    }

    [Fact]
    public async Task Create_DuplicateCode_ThrowsConflict()
    {
        _repository.Seed();

        var exception = await Assert.ThrowsAsync<ConflictException>(() =>
            CreateHandler().Handle(new CreateClientApplicationCommand("Other", "INVOICE_PLATFORM"), default));

        Assert.Equal("A client application with the same code already exists.", exception.Message);
        Assert.Equal(0, _repository.SaveCount);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("", "")]
    [InlineData("   ", "   ")]
    public void Create_EmptyNameAndCode_FailsValidation(string? name, string? code)
    {
        var result = new CreateClientApplicationCommandValidator().Validate(new CreateClientApplicationCommand(name, code));

        Assert.Equal(["Name", "Code"], result.Errors.Select(e => e.PropertyName).Distinct());
    }

    [Fact]
    public void Create_TooLongValues_FailValidation()
    {
        var result = new CreateClientApplicationCommandValidator().Validate(
            new CreateClientApplicationCommand(new string('n', 201), new string('c', 101)));

        Assert.Equal(["Name", "Code"], result.Errors.Select(e => e.PropertyName));
    }

    [Fact]
    public async Task Get_Existing_ReturnsApplication()
    {
        var existing = _repository.Seed();

        var result = await new GetClientApplicationQueryHandler(_repository).Handle(new GetClientApplicationQuery(existing.Id), default);

        Assert.Equal(ClientApplicationDto.From(existing), result);
    }

    [Fact]
    public async Task Get_Missing_ThrowsNotFound()
    {
        var exception = await Assert.ThrowsAsync<NotFoundException>(() =>
            new GetClientApplicationQueryHandler(_repository).Handle(new GetClientApplicationQuery(Guid.NewGuid()), default));

        Assert.Equal("Client application was not found.", exception.Message);
    }
}
