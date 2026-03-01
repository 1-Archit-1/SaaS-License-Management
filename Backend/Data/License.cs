namespace Backend.Data;

public class License
{
    public Guid Id { get; set; }
    public Guid OrganizationId { get; set; }
    public Organization Organization { get; set; } = null!;
    public Guid? AssignedUserId { get; set; } 
    public User? AssignedUser { get; set; }
    public LicenseType LicenseType { get; set; } = LicenseType.Standard;
    public DateTime ExpirationDate { get; set; }
    public bool AutoRenewal { get; set; }
    public bool IsActive { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

public enum LicenseType
{
    Standard,
    Premium,
    Enterprise
}