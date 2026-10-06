namespace Compass.Api.Contracts.ClientApplications;

// Properties are nullable so missing values reach FluentValidation instead of failing model binding.
public sealed record CreateClientApplicationRequest(string? Name, string? Code);
