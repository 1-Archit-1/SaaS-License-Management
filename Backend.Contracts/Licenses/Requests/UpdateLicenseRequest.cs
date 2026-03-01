namespace Backend.Contracts.Licenses.Requests;

public record UpdateLicenseRequest(
    DateTime? ExpirationDate,
    bool? AutoRenewal,
    bool? IsActive,
    string? LicenseType
);
