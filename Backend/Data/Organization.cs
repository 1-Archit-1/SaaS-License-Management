namespace Backend.Data;

public class Organization
{
    public Guid Id { get; set; }
    public required string Name { get; set; }
    
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public ICollection<Invitation> Invitations { get; set; } = new List<Invitation>();
    public ICollection<OrganizationMember> Members { get; set; } = new List<OrganizationMember>();
    public ICollection<License> Licenses { get; set; } = new List<License>();
}