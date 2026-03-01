namespace Backend.Contracts.Licenses.Requests;

public record CreateLicenseRequest(
    string LicenseType,
    int Quantity,
    Guid? AssignedUserId = null,
    bool AutoRenewal = true
);
