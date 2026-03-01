using System.Security.Claims;
using Backend.Contracts.Memberships.Requests;
using Backend.Contracts.Organizations.Responses;
using Backend.Data;
using Backend.Exceptions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Backend.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class MembershipsController(ApplicationDbContext context) : ControllerBase
{
    private readonly ApplicationDbContext _context = context;

    private Guid GetCurrentUserId()
    {
        var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (string.IsNullOrEmpty(userIdClaim))
        {
            throw new UnauthorizedException("User not authenticated");
        }
        if (!Guid.TryParse(userIdClaim, out var userId))
        {
            throw new UnauthorizedException("Invalid user ID format, must be a GUID");
        }
        return userId;
    }

    private async Task<User> GetOrCreateUser(Guid userId, string email)
    {
        var user = await _context.Users.FindAsync(userId);
        if (user == null)
        {
            var roleClaim = User.FindFirst(ClaimTypes.Role)?.Value;
            var globalRole = roleClaim?.Equals("Admin", StringComparison.OrdinalIgnoreCase) == true 
                ? GlobalRole.Admin 
                : GlobalRole.User;
            
            // Extract name from email or use default
            var emailParts = email.Split('@');
            var namePart = emailParts.Length > 0 ? emailParts[0] : "User";
            
            user = new User 
            { 
                Id = userId, 
                Email = email,
                Role = globalRole,
                FirstName = namePart,
                LastName = "",
                CreatedAt = DateTime.UtcNow,
                UpdatedAt = DateTime.UtcNow
            };
            _context.Users.Add(user);
        }
        return user;
    }

    /// <summary>
    /// Get all organizations the current user is a member of
    /// </summary>
    [HttpGet]
    public async Task<IResult> GetAllUserOrganizations()
    {
        var userId = GetCurrentUserId();

        var organizations = await _context.OrganizationMembers
            .Where(m => m.UserId == userId)
            .Include(m => m.Organization)
            .ThenInclude(o => o.Members)
            .Include(m => m.Organization)
            .ThenInclude(o => o.Licenses)
            .Select(m => new OrganizationResponse(
                m.Organization.Id,
                m.Organization.Name,
                m.Organization.Members.Count,
                m.Organization.Licenses.Count
            ))
            .ToListAsync();

        return Results.Ok(organizations);
    }

    /// <summary>
    /// Get details of a specific organization the user is a member of
    /// </summary>
    [HttpGet("{organizationId}")]
    public async Task<IResult> GetUserOrganization(Guid organizationId)
    {
        var userId = GetCurrentUserId();

        var membership = await _context.OrganizationMembers
            .Include(m => m.Organization)
            .FirstOrDefaultAsync(m => m.OrganizationId == organizationId && m.UserId == userId);

        if (membership == null)
        {
            throw new NotFoundException("You are not a member of this organization");
        }

        var memberCount = await _context.OrganizationMembers.CountAsync(m => m.OrganizationId == organizationId);
        var licenseCount = await _context.Licenses.CountAsync(l => l.OrganizationId == organizationId);
        var activeLicenseCount = await _context.Licenses.CountAsync(l => l.OrganizationId == organizationId && l.IsActive && l.ExpirationDate > DateTime.UtcNow);
        var pendingInvitations = await _context.Invitations.CountAsync(i => i.OrganizationId == organizationId && i.Status == InvitationStatus.Pending);

        return Results.Ok(new OrganizationDetailResponse(
            Id: membership.Organization.Id,
            Name: membership.Organization.Name,
            MemberCount: memberCount,
            LicenseCount: licenseCount,
            ActiveLicenseCount: activeLicenseCount,
            PendingInvitations: pendingInvitations
        ));
    }

    /// <summary>
    /// Leave an organization. Owners cannot leave if they are the last owner.
    /// Any assigned licenses will be unassigned.
    /// </summary>
    [HttpDelete("{organizationId}")]
    public async Task<IResult> LeaveOrganization(Guid organizationId)
    {
        var userId = GetCurrentUserId();

        var membership = await _context.OrganizationMembers
            .FirstOrDefaultAsync(m => m.OrganizationId == organizationId && m.UserId == userId);

        if (membership == null)
        {
            throw new NotFoundException("You are not a member of this organization");
        }

        // Prevent last owner from leaving
        if (membership.Role == MemberRole.Owner)
        {
            var ownerCount = await _context.OrganizationMembers
                .CountAsync(m => m.OrganizationId == organizationId && m.Role == MemberRole.Owner);

            if (ownerCount <= 1)
            {
                throw new BadRequestException("You are the last owner. Transfer ownership or delete the organization instead");
            }
        }

        // Unassign any licenses
        var licenses = await _context.Licenses
            .Where(l => l.OrganizationId == organizationId && l.AssignedUserId == userId)
            .ToListAsync();

        foreach (var license in licenses)
        {
            license.AssignedUserId = null;
        }

        _context.OrganizationMembers.Remove(membership);
        await _context.SaveChangesAsync();

        return Results.NoContent();
    }

    /// <summary>
    /// Accept an invitation to join an organization
    /// </summary>
    [HttpPost("invitations/accept")]
    public async Task<IResult> AcceptInvitation([FromBody] AcceptInvitationRequest request)
    {
        var userId = GetCurrentUserId();
        var userEmail = User.FindFirst(ClaimTypes.Email)?.Value;

        if (string.IsNullOrEmpty(userEmail))
        {
            throw new BadRequestException("User email not found in claims");
        }

        var invitation = await _context.Invitations
            .Include(i => i.Organization)
            .FirstOrDefaultAsync(i => i.Id == request.InvitationId);

        if (invitation == null)
        {
            throw new NotFoundException("Invitation not found");
        }

        if (invitation.Email.ToLower() != userEmail.ToLower())
        {
            throw new ForbiddenException("This invitation is not for you");
        }

        if (invitation.Status != InvitationStatus.Pending)
        {
            throw new BadRequestException($"Invitation is {invitation.Status.ToString().ToLower()}");
        }

        if (invitation.ExpiresAt < DateTime.UtcNow)
        {
            invitation.Status = InvitationStatus.Expired;
            await _context.SaveChangesAsync();
            throw new BadRequestException("Invitation has expired");
        }

        // Check if user already exists or create new one
        var user = await GetOrCreateUser(userId, userEmail);

        // Check if user is already a member
        var existingMembership = await _context.OrganizationMembers
            .FirstOrDefaultAsync(m => m.OrganizationId == invitation.OrganizationId && m.UserId == userId);

        if (existingMembership != null)
        {
            throw new BadRequestException("You are already a member of this organization");
        }

        // Create membership
        var membership = new OrganizationMember
        {
            Id = Guid.NewGuid(),
            OrganizationId = invitation.OrganizationId,
            UserId = userId,
            Role = invitation.Role,
            JoinedAt = DateTime.UtcNow
        };

        _context.OrganizationMembers.Add(membership);
        invitation.Status = InvitationStatus.Accepted;
        await _context.SaveChangesAsync();

        return Results.Ok(new OrganizationDetailResponse(
            Id: invitation.Organization.Id,
            Name: invitation.Organization.Name,
            MemberCount: await _context.OrganizationMembers.CountAsync(m => m.OrganizationId == invitation.OrganizationId),
            LicenseCount: await _context.Licenses.CountAsync(l => l.OrganizationId == invitation.OrganizationId),
            ActiveLicenseCount: await _context.Licenses.CountAsync(l => l.OrganizationId == invitation.OrganizationId && l.IsActive && l.ExpirationDate > DateTime.UtcNow),
            PendingInvitations: await _context.Invitations.CountAsync(i => i.OrganizationId == invitation.OrganizationId && i.Status == InvitationStatus.Pending)
        ));
    }
}
