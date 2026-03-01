using Microsoft.EntityFrameworkCore;

namespace Backend.Data;

public class ApplicationDbContext : DbContext
{
    public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
        : base(options)
    {
    }

    // Add your DbSet properties here
    // Example: public DbSet<Organization> Organizations { get; set; }
    public DbSet<Organization> Organizations { get; set; }
    public DbSet<OrganizationMember> OrganizationMembers { get; set; }
    public DbSet<User> Users { get; set; }
    public DbSet<License> Licenses { get; set; }
    public DbSet<Invitation> Invitations { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // User Configuration
        modelBuilder.Entity<User>(entity =>
        {
            entity.HasKey(u => u.Id);
            
            entity.Property(u => u.Email)
                .IsRequired()
                .HasMaxLength(256);
            
            entity.HasIndex(u => u.Email)
                .IsUnique();
            
            entity.Property(u => u.FirstName)
                .IsRequired(false)
                .HasMaxLength(100);
            
            entity.Property(u => u.LastName)
                .IsRequired(false)
                .HasMaxLength(100);
            
            entity.Property(u => u.Role)
                .HasConversion<string>()
                .IsRequired();
            
            entity.Property(u => u.CreatedAt)
                .IsRequired();
            
            entity.Property(u => u.UpdatedAt)
                .IsRequired();
        });

        // Organization Configuration
        modelBuilder.Entity<Organization>(entity =>
        {
            entity.HasKey(o => o.Id);
            
            entity.Property(o => o.Name)
                .IsRequired()
                .HasMaxLength(100);
            
            entity.Property(o => o.CreatedAt)
                .IsRequired();
            
            entity.Property(o => o.UpdatedAt)
                .IsRequired();
            
            entity.HasMany(o => o.Members)
                .WithOne(m => m.Organization)
                .HasForeignKey(m => m.OrganizationId)
                .OnDelete(DeleteBehavior.Cascade);
            
            entity.HasMany(o => o.Licenses)
                .WithOne(l => l.Organization)
                .HasForeignKey(l => l.OrganizationId)
                .OnDelete(DeleteBehavior.Cascade);
            
            entity.HasMany(o => o.Invitations)
                .WithOne(i => i.Organization)
                .HasForeignKey(i => i.OrganizationId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        // OrganizationMember Configuration
        modelBuilder.Entity<OrganizationMember>(entity =>
        {
            entity.HasKey(m => m.Id);
            
            entity.HasOne(m => m.User)
                .WithMany(u => u.Memberships)
                .HasForeignKey(m => m.UserId)
                .OnDelete(DeleteBehavior.Cascade);
            
            entity.HasOne(m => m.Organization)
                .WithMany(o => o.Members)
                .HasForeignKey(m => m.OrganizationId)
                .OnDelete(DeleteBehavior.Cascade);
            
            entity.Property(m => m.Role)
                .HasConversion<string>()
                .IsRequired();
            
            entity.Property(m => m.JoinedAt)
                .IsRequired();
            
            //user can only be a member of an organization once
            entity.HasIndex(m => new { m.UserId, m.OrganizationId })
                .IsUnique();
        });

        // License Configuration
        modelBuilder.Entity<License>(entity =>
        {
            entity.HasKey(l => l.Id);
            
            entity.HasOne(l => l.Organization)
                .WithMany(o => o.Licenses)
                .HasForeignKey(l => l.OrganizationId)
                .OnDelete(DeleteBehavior.Cascade);
            
            entity.HasOne(l => l.AssignedUser)
                .WithMany()
                .HasForeignKey(l => l.AssignedUserId)
                .OnDelete(DeleteBehavior.SetNull)
                .IsRequired(false);
            
            entity.Property(l => l.LicenseType)
                .HasConversion<string>()
                .IsRequired();
            
            entity.Property(l => l.ExpirationDate)
                .IsRequired();
            
            entity.Property(l => l.AutoRenewal)
                .IsRequired();
            
            entity.Property(l => l.IsActive)
                .IsRequired();
            
            entity.Property(l => l.CreatedAt)
                .IsRequired();
            
            entity.Property(l => l.UpdatedAt)
                .IsRequired();
            
            // Index for finding licenses by organization
            entity.HasIndex(l => l.OrganizationId);
            
            // Index for finding assigned licenses
            entity.HasIndex(l => l.AssignedUserId);
        });

        // Invitation Configuration
        modelBuilder.Entity<Invitation>(entity =>
        {
            entity.HasKey(i => i.Id);
            
            entity.Property(i => i.Email)
                .IsRequired()
                .HasMaxLength(256);
            
            entity.HasOne(i => i.Organization)
                .WithMany(o => o.Invitations)
                .HasForeignKey(i => i.OrganizationId)
                .OnDelete(DeleteBehavior.Cascade);
            
            entity.HasOne(i => i.InvitedBy)
                .WithMany()
                .HasForeignKey(i => i.InvitedByUserId)
                .OnDelete(DeleteBehavior.SetNull)
                .IsRequired(false);
            
            entity.Property(i => i.Role)
                .HasConversion<string>()
                .IsRequired();
            
            entity.Property(i => i.Status)
                .HasConversion<string>()
                .IsRequired();
            
            entity.Property(i => i.CreatedAt)
                .IsRequired();
            
            entity.Property(i => i.ExpiresAt)
                .IsRequired();
            
            // Index for finding invitations by email and organization
            entity.HasIndex(i => new { i.Email, i.OrganizationId, i.Status });
            
            // Index for finding invitations by organization
            entity.HasIndex(i => i.OrganizationId);
        });
    }
}
