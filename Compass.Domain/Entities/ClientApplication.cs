namespace Compass.Domain.Entities;

public class ClientApplication
{
    public Guid Id { get; set; }
    public string Name { get; set; } = null!;
    public string Code { get; set; } = null!;
    public bool IsActive { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? UpdatedAt { get; set; }

    public List<Participant> Participants { get; set; } = [];
    public List<Invoice> Invoices { get; set; } = [];
}
