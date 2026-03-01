namespace Backend.Data;

public class User
{
    public Guid Id { get; set; }

    public required string Email { get; set; }
    
    public string? FirstName { get; set; }
    
    public string? LastName { get; set; }
    
    public GlobalRole Role { get; set; } = GlobalRole.User;
    
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    
    public ICollection<OrganizationMember> Memberships { get; set; } = new List<OrganizationMember>();
}

public enum GlobalRole
{
    User,
    Admin
}