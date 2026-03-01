using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Backend.Data;
using Backend.Contracts.Licenses.Requests;
using Backend.Contracts.Licenses.Responses;
using Backend.Exceptions;
namespace Backend.Controllers;

[ApiController]
[Route("api/admin/[controller]")]
[Authorize(Roles = "Admin")]
public class LicensesController(ApplicationDbContext context) : ControllerBase
{
    private readonly ApplicationDbContext _context = context;
    /// <summary>
    /// Create one or more licenses for an organization. Admins can create licenses for any organization.
     /// </summary>
    [HttpPost("organizations/{organizationId}")]
    public async Task<IResult> CreateLicenseForOrganization(Guid organizationId, [FromBody] CreateLicenseRequest request)
    {
        int quantity = request.Quantity > 0 ? request.Quantity : 1;
        if (!Enum.TryParse<LicenseType>(request.LicenseType, true, out LicenseType licenseType))
        {
            throw new BadRequestException("Invalid license type. Valid types are: Standard, Premium, Enterprise.");
        }
        
        var licenseEntities = new List<License>();
        for (int i = 0; i < quantity; i++)
        {
            var license = new License
            {
                Id = Guid.NewGuid(),
                OrganizationId = organizationId,
                LicenseType = licenseType,
                ExpirationDate = DateTime.UtcNow.AddMinutes(10), 
                AutoRenewal = request.AutoRenewal,
                IsActive = true,
                AssignedUserId = request.AssignedUserId
            };
            licenseEntities.Add(license);
        }
        
        _context.Licenses.AddRange(licenseEntities);
        await _context.SaveChangesAsync();
        
        var licenses = licenseEntities.Select(license => new LicenseResponse(
            license.Id,
            license.LicenseType.ToString(),
            license.OrganizationId,
            license.ExpirationDate,
            license.AutoRenewal,
            license.IsActive,
            license.CreatedAt,
            license.UpdatedAt,
            license.AssignedUserId != null ? license.AssignedUserId.Value : (Guid?)null
        )).ToList();
        
        return Results.Created($"/api/admin/licenses/organizations/{organizationId}", licenses);
    }

    /// <summary>
    /// Get all licenses with pagination. Admins can view all licenses.
    /// </summary>
    [HttpGet]
    public async Task<IResult> GetAllLicenses([FromQuery] int pageNumber = 1, [FromQuery] int pageSize = 50)
    {
        if (pageNumber < 1) pageNumber = 1;
        if (pageSize < 1) pageSize = 50;
        if (pageSize > 100) pageSize = 100;
        
        var totalCount = await _context.Licenses.CountAsync();
        
        var response = await _context.Licenses
            .OrderByDescending(l => l.CreatedAt)
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .Select(l => new LicenseResponse(
                l.Id,
                l.LicenseType.ToString(),
                l.OrganizationId,
                l.ExpirationDate,
                l.AutoRenewal,
                l.IsActive,
                l.CreatedAt,
                l.UpdatedAt,
                l.AssignedUserId
            ))
            .ToListAsync();
            
        return Results.Ok(new
        {
            totalCount,
            pageNumber,
            pageSize,
            totalPages = (int)Math.Ceiling(totalCount / (double)pageSize),
            licenses = response
        });
    }

    /// <summary>
    ///   Update license details. Admins can update any license. Only provided fields will be updated.
    /// </summary>
    [HttpPut("{identifier}")]
    public async Task<IResult> UpdateLicense(Guid identifier, [FromBody] UpdateLicenseRequest request)
    {
        var license = await _context.Licenses.FindAsync(identifier);
        if (license == null)
        {
            throw new NotFoundException("License not found");
        }

        if (request.ExpirationDate.HasValue)
        {
            license.ExpirationDate = request.ExpirationDate.Value;
        }

        if (request.AutoRenewal.HasValue)
        {
            license.AutoRenewal = request.AutoRenewal.Value;
        }

        if (request.IsActive.HasValue)
        {
            license.IsActive = request.IsActive.Value;
        }

        if (!string.IsNullOrEmpty(request.LicenseType))
        {
            if (!Enum.TryParse<LicenseType>(request.LicenseType, true, out LicenseType licenseType))
            {
                throw new BadRequestException("Invalid license type. Valid types are: Standard, Premium, Enterprise.");
            }
            license.LicenseType = licenseType;
        }
        license.UpdatedAt = DateTime.UtcNow;
        await _context.SaveChangesAsync();

        return Results.Ok(new LicenseResponse(
            license.Id,
            license.LicenseType.ToString(),
            license.OrganizationId,
            license.ExpirationDate,
            license.AutoRenewal,
            license.IsActive,
            license.CreatedAt,
            license.UpdatedAt,
            license.AssignedUserId
        ));
    }

    /// <summary>
    /// Cancel a license. This marks the license as inactive and unassigns it from any user. 
    /// </summary>
    [HttpDelete("{identifier}")]
    public async Task<IResult> CancelLicense(Guid identifier)
    {
        var license = await _context.Licenses.FindAsync(identifier);
        if (license == null)
        {
            throw new NotFoundException("License not found");
        }

        // Mark as inactive and unassign from user
        license.IsActive = false;
        license.AssignedUserId = null;
        license.UpdatedAt = DateTime.UtcNow;
        
        await _context.SaveChangesAsync();

        return Results.Ok(new { message = "License cancelled successfully", licenseId = license.Id });
    }
}
