namespace Backend.Contracts.Organizations.Responses;

public record OrganizationResponse(
    Guid Id,
    string Name,
    int MemberCount,
    int LicenseCount
);
