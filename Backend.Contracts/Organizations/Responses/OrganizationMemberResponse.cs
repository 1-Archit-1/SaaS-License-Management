namespace Backend.Contracts.Organizations.Responses;

public record OrganizationMemberResponse(
    Guid Id,
    Guid UserId,
    string Email,
    string FirstName,
    string LastName,
    string Role,
    DateTime JoinedAt,
    bool HasLicense,
    Guid? LicenseId,
    string? LicenseType,
    DateTime? LicenseExpirationDate
);
