namespace Backend.Contracts.Organizations.Responses;

public record InvitationResponse(
    Guid Id,
    string Email,
    string Role,
    string Status,
    DateTime CreatedAt,
    DateTime ExpiresAt,
    Guid OrganizationId,
    string OrganizationName,
    string? InvitedBy
);
