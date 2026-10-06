using Compass.Domain.Enums;

namespace Compass.Domain.Entities;

public class Participant
{
    public Guid Id { get; set; }
    public Guid ClientApplicationId { get; set; }
    public string Name { get; set; } = null!;
    public CompassEnvironment Environment { get; set; }
    public bool IsActive { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? UpdatedAt { get; set; }

    public ClientApplication ClientApplication { get; set; } = null!;
    public List<ParticipantIdentifier> Identifiers { get; set; } = [];
    public List<ParticipantCapability> Capabilities { get; set; } = [];
}
