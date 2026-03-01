namespace Backend.Contracts.Organizations.Responses;

public record OrganizationDetailResponse(
    Guid Id,
    string Name,
    int MemberCount,
    int LicenseCount,
    int ActiveLicenseCount,
    int PendingInvitations
);
