namespace Backend.Data;

public class OrganizationMember
{
    public Guid Id { get; set; }

    public Guid UserId { get; set; }

    public Guid OrganizationId { get; set; }

    public User User { get; set; } = null!;

    public Organization Organization { get; set; } = null!;

    public MemberRole Role { get; set; }
    
    public DateTime JoinedAt { get; set; } = DateTime.UtcNow;
}

public enum MemberRole
{
    Member,
    Owner
}