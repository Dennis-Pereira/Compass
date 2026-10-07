namespace Compass.Application.Participants.Models;

/// <summary>An identifier supplied as input to <see cref="Commands.CreateParticipantCommand"/>.</summary>
public sealed record CreateParticipantIdentifierDto(string? Scheme, string? Value, bool IsPrimary)
{
    public string? Scheme { get; } = Scheme?.Trim();
    public string? Value { get; } = Value?.Trim();
}
