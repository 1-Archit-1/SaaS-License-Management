namespace Backend.Data;

public class Invitation
{
    public Guid Id { get; set; } = Guid.NewGuid();
    
    public string Email { get; set; } = string.Empty;
    
    public Guid OrganizationId { get; set; }
    public Organization Organization { get; set; } = null!;

    public MemberRole Role { get; set; }

    public InvitationStatus Status { get; set; } = InvitationStatus.Pending;
    
    public Guid? InvitedByUserId { get; set; }
    public User? InvitedBy { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime ExpiresAt { get; set; } = DateTime.UtcNow.AddDays(7); 
}

public enum InvitationStatus
{
    Pending,
    Accepted,
    Canceled,
    Expired
}