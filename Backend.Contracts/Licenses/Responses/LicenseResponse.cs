namespace Backend.Contracts.Licenses.Responses;

public record LicenseListResponse(
    IEnumerable<LicenseResponse> Licenses
);

public record LicenseResponse(
    Guid Id,
    string LicenseType,
    Guid OrganizationId,
    DateTime ExpirationDate,
    bool AutoRenewal,
    bool IsActive,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    Guid? AssignedUserId
);