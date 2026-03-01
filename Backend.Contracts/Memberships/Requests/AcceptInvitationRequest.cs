namespace Backend.Contracts.Memberships.Requests;

public record AcceptInvitationRequest(
    Guid InvitationId
);
