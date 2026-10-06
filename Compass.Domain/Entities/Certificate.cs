using Compass.Domain.Enums;

namespace Compass.Domain.Entities;

/// <summary>
/// Certificate metadata only. Private keys, passwords and other secret material are never stored here;
/// <see cref="StoreReference"/> points to where the real certificate is held.
/// </summary>
public class Certificate
{
    public Guid Id { get; set; }
    public string Name { get; set; } = null!;
    public CompassEnvironment Environment { get; set; }
    public string Thumbprint { get; set; } = null!;
    public string Subject { get; set; } = null!;
    public string Issuer { get; set; } = null!;
    public string SerialNumber { get; set; } = null!;
    public DateTimeOffset ValidFrom { get; set; }
    public DateTimeOffset ValidTo { get; set; }
    public string StoreReference { get; set; } = null!;
    public bool IsActive { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? UpdatedAt { get; set; }
}
