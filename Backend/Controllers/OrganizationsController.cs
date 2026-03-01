using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using Backend.Contracts.Organizations.Requests;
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
public class OrganizationsController(ApplicationDbContext context) : ControllerBase
{
    private readonly ApplicationDbContext _context = context;

    private Guid GetCurrentUserId()
    {
        var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        Console.WriteLine($"Extracted user ID claim: {userIdClaim}"); 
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

    private bool IsSystemAdmin()
    {
        var roleClaim = User.FindFirst(ClaimTypes.Role)?.Value;
        return roleClaim?.Equals("Admin", StringComparison.OrdinalIgnoreCase) == true;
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
            
            // Extract name from email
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

    private async Task<OrganizationMember> GetMembershipOrThrow(Guid organizationId, Guid userId)
    {
        var membership = await _context.OrganizationMembers
            .FirstOrDefaultAsync(m => m.OrganizationId == organizationId && m.UserId == userId);
        
        if (membership == null)
        {
            throw new ForbiddenException("You are not a member of this organization");
        }
        
        return membership;
    }

    private async Task ValidateOwner(Guid organizationId, Guid userId)
    {
        // System admins bypass
        if (IsSystemAdmin())
        {
            return;
        }
        
        var membership = await GetMembershipOrThrow(organizationId, userId);
        
        if (membership.Role != MemberRole.Owner)
        {
            throw new ForbiddenException("Only organization owners can perform this action");
        }
    }

    private async Task<(int MemberCount, int LicenseCount, int ActiveLicenseCount, int PendingInvitations)> GetOrganizationStats(Guid organizationId)
    {
        var memberCount = await _context.OrganizationMembers.CountAsync(m => m.OrganizationId == organizationId);
        var licenseCount = await _context.Licenses.CountAsync(l => l.OrganizationId == organizationId);
        var activeLicenseCount = await _context.Licenses.CountAsync(l => l.OrganizationId == organizationId && l.IsActive && l.ExpirationDate > DateTime.UtcNow);
        var pendingInvitations = await _context.Invitations.CountAsync(i => i.OrganizationId == organizationId && i.Status == InvitationStatus.Pending);

        return (memberCount, licenseCount, activeLicenseCount, pendingInvitations);
    }

    /// <summary>
    /// Create a new organization. The creator becomes the owner. 
    /// If the user does not exist in the database, they will be created with a default role of User.
    /// </summary>
    [HttpPost]
    public async Task<IResult> CreateOrganization([FromBody] CreateOrganizationRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
        {
            throw new BadRequestException("Organization name is required");
        }

        var userId = GetCurrentUserId();
        var userEmail = User.FindFirst(ClaimTypes.Email)?.Value ?? "unknown@example.com";

        // Ensure user exists in database
        var user = await GetOrCreateUser(userId, userEmail);

        var organization = new Organization
        {
            Id = Guid.NewGuid(),
            Name = request.Name,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };

        _context.Organizations.Add(organization);

        // Add creator as owner
        var membership = new OrganizationMember
        {
            Id = Guid.NewGuid(),
            OrganizationId = organization.Id,
            UserId = userId,
            Role = MemberRole.Owner,
            JoinedAt = DateTime.UtcNow
        };

        _context.OrganizationMembers.Add(membership);
        await _context.SaveChangesAsync();

        return Results.Created($"/api/organizations/{organization.Id}", new OrganizationDetailResponse(
            Id: organization.Id,
            Name: organization.Name,
            MemberCount: 1,
            LicenseCount: 0,
            ActiveLicenseCount: 0,
            PendingInvitations: 0
        ));
    }

    /// <summary>
    /// Update organization details. Only owners can update. System admins can update any organization.
    /// </summary>
    [HttpPut("{organizationId}")]
    public async Task<IResult> UpdateOrganization(Guid organizationId, [FromBody] UpdateOrganizationRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
        {
            throw new BadRequestException("Organization name is required");
        }

        var userId = GetCurrentUserId();
        await ValidateOwner(organizationId, userId);

        var organization = await _context.Organizations.FindAsync(organizationId);
        if (organization == null)
        {
            throw new NotFoundException("Organization not found");
        }

        organization.Name = request.Name;
        organization.UpdatedAt = DateTime.UtcNow;
        await _context.SaveChangesAsync();

        var stats = await GetOrganizationStats(organizationId);

        return Results.Ok(new OrganizationDetailResponse(
            Id: organization.Id,
            Name: organization.Name,
            MemberCount: stats.MemberCount,
            LicenseCount: stats.LicenseCount,
            ActiveLicenseCount: stats.ActiveLicenseCount,
            PendingInvitations: stats.PendingInvitations
        ));
    }

    /// <summary>
    /// Delete an organization. Only owners can delete. System admins can delete any organization.
    /// All memberships and licenses will be deleted as well.
    /// </summary>
    [HttpDelete("{organizationId}")]
    public async Task<IResult> DeleteOrganization(Guid organizationId)
    {
        var userId = GetCurrentUserId();
        await ValidateOwner(organizationId, userId);

        var organization = await _context.Organizations.FindAsync(organizationId);
        if (organization == null)
        {
            throw new NotFoundException("Organization not found");
        }

        _context.Organizations.Remove(organization);
        await _context.SaveChangesAsync();

        return Results.NoContent();
    }

    /// <summary>
    /// Invite a user to join the organization.
    /// Only owners can invite. System admins can invite to any organization.
    /// </summary>
    [HttpPost("{organizationId}/invite")]
    public async Task<IResult> InviteUserToOrganization(Guid organizationId, [FromBody] InviteUserRequest request)
    {
        if (!new EmailAddressAttribute().IsValid(request.Email))
        {
            throw new BadRequestException("Invalid email format");
        }

        var userId = GetCurrentUserId();

        // Ensure the inviting user exists in database to prevent FK constraint violations
        var invitingUser = await _context.Users.FindAsync(userId);
        if (invitingUser == null)
        {
            throw new BadRequestException("User must exist in the database before inviting others. Please create an organization first or accept an invitation.");
        }

        await ValidateOwner(organizationId, userId);

        var organization = await _context.Organizations.FindAsync(organizationId);
        if (organization == null)
        {
            throw new NotFoundException("Organization not found");
        }

        // Check if user is already member
        var existingMember = await _context.OrganizationMembers
            .Include(m => m.User)
            .FirstOrDefaultAsync(m => m.OrganizationId == organizationId && m.User.Email == request.Email);

        if (existingMember != null)
        {
            throw new BadRequestException("User is already a member of this organization");
        }

        // Check if theres already a pending invitation
        var existingInvitation = await _context.Invitations
            .FirstOrDefaultAsync(i => i.OrganizationId == organizationId && i.Email == request.Email && i.Status == InvitationStatus.Pending && i.ExpiresAt > DateTime.UtcNow);

        if (existingInvitation != null)
        {
            throw new BadRequestException("An invitation for this email already exists");
        }

        // Validate role
        if (!Enum.TryParse<MemberRole>(request.Role, true, out var role))
        {
            throw new BadRequestException("Invalid role. Must be Owner or Member");
        }

        var invitation = new Invitation
        {
            Id = Guid.NewGuid(),
            Email = request.Email,
            OrganizationId = organizationId,
            Role = role,
            Status = InvitationStatus.Pending,
            InvitedByUserId = userId,
            CreatedAt = DateTime.UtcNow,
            ExpiresAt = DateTime.UtcNow.AddDays(7)
        };

        _context.Invitations.Add(invitation);
        await _context.SaveChangesAsync();

        return Results.Created($"/api/organizations/{organizationId}/invitations/{invitation.Id}", new InvitationResponse(
            Id: invitation.Id,
            Email: invitation.Email,
            Role: invitation.Role.ToString(),
            Status: invitation.Status.ToString(),
            CreatedAt: invitation.CreatedAt,
            ExpiresAt: invitation.ExpiresAt,
            OrganizationId: organization.Id,
            OrganizationName: organization.Name,
            InvitedBy: userId.ToString()
        ));
    }

    /// <summary>
    /// Remove a user from the organization. 
    /// Only owners can remove. System admins can remove from any organization.
    /// </summary>
    /// <param name="organizationId">The unique identifier of the organization</param>
    /// <param name="userId">The unique identifier of the user to be removed</param>
    /// <returns></returns>
    /// <exception cref="BadRequestException"></exception>
    /// <exception cref="NotFoundException"></exception>
    [HttpPost("{organizationId}/users/{userId}/remove")]
    public async Task<IResult> RemoveUserFromOrganization(Guid organizationId, string userId)
    {
        if (!Guid.TryParse(userId, out var targetUserId))
        {
            throw new BadRequestException("Invalid user ID format");
        }

        var currentUserId = GetCurrentUserId();
        await ValidateOwner(organizationId, currentUserId);

        var organization = await _context.Organizations.FindAsync(organizationId);
        if (organization == null)
        {
            throw new NotFoundException("Organization not found");
        }

        var membership = await _context.OrganizationMembers
            .FirstOrDefaultAsync(m => m.OrganizationId == organizationId && m.UserId == targetUserId);

        if (membership == null)
        {
            throw new NotFoundException("User is not a member of this organization");
        }

        // Dont remove the last owner
        if (membership.Role == MemberRole.Owner)
        {
            var ownerCount = await _context.OrganizationMembers
                .CountAsync(m => m.OrganizationId == organizationId && m.Role == MemberRole.Owner);

            if (ownerCount <= 1)
            {
                throw new BadRequestException("Cannot remove the last owner. Transfer ownership or delete the organization instead");
            }
        }

        // Unassign licenses
        var licenses = await _context.Licenses
            .Where(l => l.OrganizationId == organizationId && l.AssignedUserId == targetUserId)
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
    /// Assign a license to a user. Only owners can assign. System admins can assign for any organization.
     /// User must be a member of the organization. License must be active and not expired. 
     /// A license can only be assigned to one user at a time.
    /// </summary>
    /// <param name="organizationId">The unique identifier of the organization</param>
    /// <param name="userId">The unique identifier of the user</param>
    /// <param name="request">The request containing license details</param>
    /// <returns></returns>
    /// <exception cref="BadRequestException"></exception>
    /// <exception cref="NotFoundException"></exception>
    [HttpPost("{organizationId}/users/{userId}/license")]
    public async Task<IResult> AssignLicenseToUser(Guid organizationId, string userId, [FromBody] AssignLicenseRequest request)
    {
        if (!Guid.TryParse(userId, out var targetUserId))
        {
            throw new BadRequestException("Invalid user ID format");
        }

        var currentUserId = GetCurrentUserId();
        await ValidateOwner(organizationId, currentUserId);

        var organization = await _context.Organizations.FindAsync(organizationId);
        if (organization == null)
        {
            throw new NotFoundException("Organization not found");
        }

        var membership = await _context.OrganizationMembers
            .FirstOrDefaultAsync(m => m.OrganizationId == organizationId && m.UserId == targetUserId);

        if (membership == null)
        {
            throw new NotFoundException("User is not a member of this organization");
        }

        var license = await _context.Licenses.FindAsync(request.LicenseId);
        if (license == null)
        {
            throw new NotFoundException("License not found");
        }

        if (license.OrganizationId != organizationId)
        {
            throw new BadRequestException("License does not belong to this organization");
        }

        if (license.AssignedUserId != null)
        {
            throw new BadRequestException("License is already assigned to another user");
        }

        if (!license.IsActive || license.ExpirationDate < DateTime.UtcNow)
        {
            throw new BadRequestException("License is expired or inactive");
        }

        license.AssignedUserId = targetUserId;
        await _context.SaveChangesAsync();

        return Results.Ok(new { message = "License assigned successfully", licenseId = license.Id, licenseType = license.LicenseType.ToString() });
    }

    /// <summary>
    /// Unassign a specific license from a user. Only owners can unassign. System admins can unassign for any organization.
     /// License must belong to the organization and be currently assigned to the user.
    /// </summary>
    /// <param name="organizationId">The unique identifier of the organization</param>
    /// <param name="userId">The unique identifier of the user</param>
    /// <param name="licenseId">The unique identifier of the license to unassign</param>
    /// <returns></returns>
    /// <exception cref="BadRequestException"></exception>
    /// <exception cref="NotFoundException"></exception>
    [HttpDelete("{organizationId}/users/{userId}/license/{licenseId}")]
    public async Task<IResult> UnassignLicenseFromUser(Guid organizationId, string userId, Guid licenseId)
    {
        if (!Guid.TryParse(userId, out var targetUserId))
        {
            throw new BadRequestException("Invalid user ID format");
        }

        var currentUserId = GetCurrentUserId();
        await ValidateOwner(organizationId, currentUserId);

        var organization = await _context.Organizations.FindAsync(organizationId);
        if (organization == null)
        {
            throw new NotFoundException("Organization not found");
        }

        var license = await _context.Licenses.FindAsync(licenseId);
        if (license == null)
        {
            throw new NotFoundException("License not found");
        }

        if (license.OrganizationId != organizationId)
        {
            throw new BadRequestException("License does not belong to this organization");
        }

        if (license.AssignedUserId != targetUserId)
        {
            throw new BadRequestException("License is not assigned to this user");
        }

        license.AssignedUserId = null;
        await _context.SaveChangesAsync();

        return Results.NoContent();
    }

    /// <summary>
    /// Get organization details. Only system admins and organization owners can access.
    /// </summary>
    /// <param name="organizationId">The unique identifier of the organization</param>
    /// <returns></returns>
    /// <exception cref="NotFoundException"></exception>
    [HttpGet("{organizationId}")]
    public async Task<IResult> GetOrganization(Guid organizationId)
    {
        var userId = GetCurrentUserId();
        
        // Only system admins and organization owners can access
        await ValidateOwner(organizationId, userId);

        var organization = await _context.Organizations.FindAsync(organizationId);
        if (organization == null)
        {
            throw new NotFoundException("Organization not found");
        }

        var stats = await GetOrganizationStats(organizationId);

        return Results.Ok(new OrganizationDetailResponse(
            Id: organization.Id,
            Name: organization.Name,
            MemberCount: stats.MemberCount,
            LicenseCount: stats.LicenseCount,
            ActiveLicenseCount: stats.ActiveLicenseCount,
            PendingInvitations: stats.PendingInvitations
        ));
    }

    /// <summary>
    /// Get all organizations. Only system admins can access this endpoint.
    /// Regular users should use the memberships API to see their organizations.
    /// Supports pagination, filtering, and sorting.
    /// </summary>
    /// <param name="pageNumber">Page number (default: 1)</param>
    /// <param name="pageSize">Page size (default: 50, max: 100)</param>
    /// <param name="sortBy">Sort field: name, createdat, membercount, licensecount (default: name)</param>
    /// <param name="sortOrder">Sort order: asc, desc (default: asc)</param>
    /// <param name="search">Search by organization name</param>
    /// <returns></returns>
    [HttpGet]
    public async Task<IResult> GetAllOrganization(
        [FromQuery] int pageNumber = 1, 
        [FromQuery] int pageSize = 50,
        [FromQuery] string? sortBy = "name",
        [FromQuery] string sortOrder = "asc",
        [FromQuery] string? search = null)
    {
        if (pageNumber < 1) pageNumber = 1;
        if (pageSize < 1) pageSize = 50;
        if (pageSize > 100) pageSize = 100;

        // Only system admins can view all organizations
        if (!IsSystemAdmin())
        {
            throw new ForbiddenException("Only system administrators can view all organizations. Use the memberships API to see your organizations.");
        }

        var query = _context.Organizations
            .Include(o => o.Members)
            .Include(o => o.Licenses)
            .AsQueryable();

        // Simplistic search filter
        if (!string.IsNullOrEmpty(search))
        {
            var searchLower = search.ToLower();
            query = query.Where(o => o.Name.ToLower().Contains(searchLower));
        }

        // Apply sorting
        query = sortBy?.ToLower() switch
        {
            "createdat" => sortOrder.ToLower() == "desc"
                ? query.OrderByDescending(o => o.CreatedAt)
                : query.OrderBy(o => o.CreatedAt),
            "membercount" => sortOrder.ToLower() == "desc"
                ? query.OrderByDescending(o => o.Members.Count)
                : query.OrderBy(o => o.Members.Count),
            "licensecount" => sortOrder.ToLower() == "desc"
                ? query.OrderByDescending(o => o.Licenses.Count)
                : query.OrderBy(o => o.Licenses.Count),
            _ => sortOrder.ToLower() == "desc"
                ? query.OrderByDescending(o => o.Name)
                : query.OrderBy(o => o.Name)
        };

        var totalCount = await query.CountAsync();

        var allOrganizations = await query
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .Select(o => new OrganizationResponse(
                o.Id,
                o.Name,
                o.Members.Count,
                o.Licenses.Count
            ))
            .ToListAsync();

        return Results.Ok(new
        {
            totalCount,
            pageNumber,
            pageSize,
            totalPages = (int)Math.Ceiling(totalCount / (double)pageSize),
            organizations = allOrganizations
        });
    }

    /// <summary>
    /// Get all pending invitations for an organization. 
    /// System admins can view any organization's invitations, 
    /// regular users must be owners.
    /// Supports pagination, filtering, and sorting.
    /// </summary>
    /// <param name="organizationId"></param>
    /// <param name="pageNumber">Page number (default: 1)</param>
    /// <param name="pageSize">Page size (default: 50, max: 100)</param>
    /// <param name="sortBy">Sort field: email, createdat, expiresat, role (default: createdat)</param>
    /// <param name="sortOrder">Sort order: asc, desc (default: desc)</param>
    /// <param name="status">Filter by status: Pending, Accepted, Canceled (default: Pending non-expired)</param>
    /// <param name="role">Filter by role: Owner, Member</param>
    /// <returns></returns>
    [HttpGet("{organizationId}/invitations")]
    public async Task<IResult> GetAllInvitations(
        Guid organizationId, 
        [FromQuery] int pageNumber = 1, 
        [FromQuery] int pageSize = 50,
        [FromQuery] string? sortBy = "createdat",
        [FromQuery] string sortOrder = "desc",
        [FromQuery] string? status = null,
        [FromQuery] string? role = null)
    {
        if (pageNumber < 1) pageNumber = 1;
        if (pageSize < 1) pageSize = 50;
        if (pageSize > 100) pageSize = 100;

        var userId = GetCurrentUserId();
        await ValidateOwner(organizationId, userId);

        var query = _context.Invitations
            .Where(i => i.OrganizationId == organizationId)
            .AsQueryable();

        // Apply status filter
        if (!string.IsNullOrEmpty(status) && Enum.TryParse<InvitationStatus>(status, true, out var statusEnum))
        {
            query = query.Where(i => i.Status == statusEnum);
        }
        else
        {
            // Default: only show pending non-expired invitations
            query = query.Where(i => i.Status == InvitationStatus.Pending && i.ExpiresAt > DateTime.UtcNow);
        }

        // Apply role filter
        if (!string.IsNullOrEmpty(role) && Enum.TryParse<MemberRole>(role, true, out var roleEnum))
        {
            query = query.Where(i => i.Role == roleEnum);
        }

        // Apply sorting
        query = sortBy?.ToLower() switch
        {
            "email" => sortOrder.ToLower() == "desc"
                ? query.OrderByDescending(i => i.Email)
                : query.OrderBy(i => i.Email),
            "expiresat" => sortOrder.ToLower() == "desc"
                ? query.OrderByDescending(i => i.ExpiresAt)
                : query.OrderBy(i => i.ExpiresAt),
            "role" => sortOrder.ToLower() == "desc"
                ? query.OrderByDescending(i => i.Role)
                : query.OrderBy(i => i.Role),
            _ => sortOrder.ToLower() == "desc"
                ? query.OrderByDescending(i => i.CreatedAt)
                : query.OrderBy(i => i.CreatedAt)
        };

        var totalCount = await query.CountAsync();

        var invitations = await query
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .Include(i => i.Organization)
            .Include(i => i.InvitedBy)
            .Select(i => new InvitationResponse(
                i.Id,
                i.Email,
                i.Role.ToString(),
                i.Status.ToString(),
                i.CreatedAt,
                i.ExpiresAt,
                i.OrganizationId,
                i.Organization.Name,
                i.InvitedBy != null ? i.InvitedBy.FirstName + " " + i.InvitedBy.LastName : null
            ))
            .ToListAsync();

        return Results.Ok(new
        {
            totalCount,
            pageNumber,
            pageSize,
            totalPages = (int)Math.Ceiling(totalCount / (double)pageSize),
            invitations
        });
    }

    /// <summary>
    /// Get invitation details. 
    /// System admins can view any organization's invitations, regular users must be owners
    /// </summary>
    [HttpGet("{organizationId}/invitations/{identifier}")]
    public async Task<IResult> GetInvitation(Guid organizationId, Guid identifier)
    {
        var userId = GetCurrentUserId();
        await ValidateOwner(organizationId, userId);

        var invitation = await _context.Invitations
            .Include(i => i.Organization)
            .Include(i => i.InvitedBy)
            .FirstOrDefaultAsync(i => i.Id == identifier && i.OrganizationId == organizationId && i.ExpiresAt > DateTime.UtcNow && i.Status == InvitationStatus.Pending);

        if (invitation == null)
        {
            throw new NotFoundException("Invitation not found");
        }

        return Results.Ok(new InvitationResponse(
            Id: invitation.Id,
            Email: invitation.Email,
            Role: invitation.Role.ToString(),
            Status: invitation.Status.ToString(),
            CreatedAt: invitation.CreatedAt,
            ExpiresAt: invitation.ExpiresAt,
            OrganizationId: invitation.OrganizationId,
            OrganizationName: invitation.Organization.Name,
            InvitedBy: userId.ToString()
        ));
    }

    /// <summary>
    /// Cancel an invitation. Only owners can cancel. System admins can cancel any organization's invitations.
    /// </summary>
    /// <param name="organizationId"></param>
    /// <param name="identifier"></param>
    /// <returns></returns>
    /// <exception cref="NotFoundException"></exception>
    /// <exception cref="BadRequestException"></exception>
    [HttpDelete("{organizationId}/invitations/{identifier}")]
    public async Task<IResult> CancelInvitation(Guid organizationId, Guid identifier)
    {
        var userId = GetCurrentUserId();
        await ValidateOwner(organizationId, userId);

        var invitation = await _context.Invitations
            .FirstOrDefaultAsync(i => i.Id == identifier && i.OrganizationId == organizationId);

        if (invitation == null)
        {
            throw new NotFoundException("Invitation not found");
        }

        if (invitation.Status != InvitationStatus.Pending)
        {
            throw new BadRequestException("Can only cancel pending invitations");
        }

        invitation.Status = InvitationStatus.Canceled;
        await _context.SaveChangesAsync();

        return Results.NoContent();
    }

    /// <summary>
    /// Get all users in the organization. 
    /// System admins can view any organization's users, regular users must be owners.
    /// Supports pagination, filtering, and sorting.
    /// </summary>
    /// <param name="organizationId"></param>
    /// <param name="pageNumber">Page number (default: 1)</param>
    /// <param name="pageSize">Page size (default: 50, max: 100)</param>
    /// <param name="sortBy">Sort field: email, role, joinedat (default: email)</param>
    /// <param name="sortOrder">Sort order: asc, desc (default: asc)</param>
    /// <param name="role">Filter by role: Owner, Member</param>
    /// <param name="hasLicense">Filter by license status: true, false</param>
    /// <param name="search">Search by name or email</param>
    /// <returns></returns>
    [HttpGet("{organizationId}/users")]
    public async Task<IResult> GetAllUsers(
        Guid organizationId, 
        [FromQuery] int pageNumber = 1, 
        [FromQuery] int pageSize = 50,
        [FromQuery] string? sortBy = "email",
        [FromQuery] string sortOrder = "asc",
        [FromQuery] string? role = null,
        [FromQuery] bool? hasLicense = null,
        [FromQuery] string? search = null)
    {
        if (pageNumber < 1) pageNumber = 1;
        if (pageSize < 1) pageSize = 50;
        if (pageSize > 100) pageSize = 100;

        var userId = GetCurrentUserId();
        await ValidateOwner(organizationId, userId);

        var query = _context.OrganizationMembers
            .Where(m => m.OrganizationId == organizationId)
            .Include(m => m.User)
            .AsQueryable();

        // Apply role filter
        if (!string.IsNullOrEmpty(role) && Enum.TryParse<MemberRole>(role, true, out var roleEnum))
        {
            query = query.Where(m => m.Role == roleEnum);
        }

        // Simplistic search filter
        if (!string.IsNullOrEmpty(search))
        {
            var searchLower = search.ToLower();
            query = query.Where(m =>
                m.User.Email.ToLower().Contains(searchLower) ||
                (m.User.FirstName != null && m.User.FirstName.ToLower().Contains(searchLower)) ||
                (m.User.LastName != null && m.User.LastName.ToLower().Contains(searchLower))
            );
        }

        // Apply license filter
        if (hasLicense.HasValue)
        {
            if (hasLicense.Value)
            {
                query = query.Where(m => _context.Licenses
                    .Any(l => l.OrganizationId == organizationId && l.AssignedUserId == m.UserId));
            }
            else
            {
                query = query.Where(m => !_context.Licenses
                    .Any(l => l.OrganizationId == organizationId && l.AssignedUserId == m.UserId));
            }
        }

        // Apply sorting
        query = sortBy?.ToLower() switch
        {
            "role" => sortOrder.ToLower() == "desc"
                ? query.OrderByDescending(m => m.Role)
                : query.OrderBy(m => m.Role),
            "joinedat" => sortOrder.ToLower() == "desc"
                ? query.OrderByDescending(m => m.JoinedAt)
                : query.OrderBy(m => m.JoinedAt),
            _ => sortOrder.ToLower() == "desc"
                ? query.OrderByDescending(m => m.User.Email)
                : query.OrderBy(m => m.User.Email)
        };

        var totalCount = await query.CountAsync();

        var members = await query
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .Select(m => new
            {
                m,
                License = _context.Licenses
                    .FirstOrDefault(l => l.OrganizationId == organizationId && l.AssignedUserId == m.UserId)
            })
            .ToListAsync();

        var users = members.Select(item => new OrganizationMemberResponse(
            Id: item.m.Id,
            UserId: item.m.UserId,
            Email: item.m.User.Email,
            FirstName: string.IsNullOrEmpty(item.m.User.FirstName) ? "Unknown" : item.m.User.FirstName,
            LastName: string.IsNullOrEmpty(item.m.User.LastName) ? "Unknown" : item.m.User.LastName,
            Role: item.m.Role.ToString(),
            JoinedAt: item.m.JoinedAt,
            HasLicense: item.License != null,
            LicenseId: item.License?.Id,
            LicenseType: item.License?.LicenseType.ToString(),
            LicenseExpirationDate: item.License?.ExpirationDate
        )).ToList();

        return Results.Ok(new
        {
            totalCount,
            pageNumber,
            pageSize,
            totalPages = (int)Math.Ceiling(totalCount / (double)pageSize),
            users
        });
    }

    /// <summary>
    /// Get details of a user in the organization. 
    /// System admins can view any organization's users, regular users must be Owners.
    /// </summary>
    /// <param name="organizationId"></param>
    /// <param name="userId"></param>
    /// <returns></returns>
    /// <exception cref="BadRequestException"></exception>
    /// <exception cref="NotFoundException"></exception>
    [HttpGet("{organizationId}/users/{userId}")]
    public async Task<IResult> GetUser(Guid organizationId, string userId)
    {
        if (!Guid.TryParse(userId, out var targetUserId))
        {
            throw new BadRequestException("Invalid user ID format");
        }

        var currentUserId = GetCurrentUserId();
        await ValidateOwner(organizationId, currentUserId);

        var membership = await _context.OrganizationMembers
            .Include(m => m.User)
            .FirstOrDefaultAsync(m => m.OrganizationId == organizationId && m.UserId == targetUserId);

        if (membership == null)
        {
            throw new NotFoundException("User is not a member of this organization");
        }

        var license = await _context.Licenses
            .FirstOrDefaultAsync(l => l.OrganizationId == organizationId && l.AssignedUserId == targetUserId);

        return Results.Ok(new OrganizationMemberResponse(
            Id: membership.Id,
            UserId: membership.UserId,
            Email: membership.User.Email,
            FirstName: string.IsNullOrEmpty(membership.User.FirstName) ? "Unknown" : membership.User.FirstName,
            LastName: string.IsNullOrEmpty(membership.User.LastName) ? "Unknown" : membership.User.LastName,
            Role: membership.Role.ToString(),
            JoinedAt: membership.JoinedAt,
            HasLicense: license != null,
            LicenseId: license?.Id,
            LicenseType: license?.LicenseType.ToString(),
            LicenseExpirationDate: license?.ExpirationDate
        ));
    }

    /// <summary>
    /// Update a user's role in the organization. Only owners can update roles. 
    /// System admins can update any organization's users.
    /// </summary>
    /// <param name="organizationId"></param>
    /// <param name="userId"></param>
    /// <param name="request"></param>
    /// <returns></returns>
    /// <exception cref="BadRequestException"></exception>
    /// <exception cref="NotFoundException"></exception>
    [HttpPut("{organizationId}/users/{userId}/role")]
    public async Task<IResult> UpdateUserRole(Guid organizationId, string userId, [FromBody] UpdateUserRoleRequest request)
    {
        if (!Guid.TryParse(userId, out var targetUserId))
        {
            throw new BadRequestException("Invalid user ID format");
        }

        var currentUserId = GetCurrentUserId();
        await ValidateOwner(organizationId, currentUserId);

        if (!Enum.TryParse<MemberRole>(request.Role, true, out var newRole))
        {
            throw new BadRequestException("Invalid role. Must be Owner or Member");
        }

        var membership = await _context.OrganizationMembers
            .FirstOrDefaultAsync(m => m.OrganizationId == organizationId && m.UserId == targetUserId);

        if (membership == null)
        {
            throw new NotFoundException("User is not a member of this organization");
        }

        // Prevent removing the last owner
        if (membership.Role == MemberRole.Owner && newRole != MemberRole.Owner)
        {
            var ownerCount = await _context.OrganizationMembers
                .CountAsync(m => m.OrganizationId == organizationId && m.Role == MemberRole.Owner);

            if (ownerCount <= 1)
            {
                throw new BadRequestException("Cannot change the role of the last owner. Assign another owner first");
            }
        }

        membership.Role = newRole;
        await _context.SaveChangesAsync();

        var license = await _context.Licenses
            .FirstOrDefaultAsync(l => l.OrganizationId == organizationId && l.AssignedUserId == targetUserId);

        return Results.Ok(new OrganizationMemberResponse(
            Id: membership.Id,
            UserId: membership.UserId,
            Email: membership.User.Email,
            FirstName: string.IsNullOrEmpty(membership.User.FirstName) ? "Unknown" : membership.User.FirstName,
            LastName: string.IsNullOrEmpty(membership.User.LastName) ? "Unknown" : membership.User.LastName,
            Role: membership.Role.ToString(),
            JoinedAt: membership.JoinedAt,
            HasLicense: license != null,
            LicenseId: license?.Id,
            LicenseType: license?.LicenseType.ToString(),
            LicenseExpirationDate: license?.ExpirationDate
        ));
    }
}
