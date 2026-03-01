namespace Backend.Contracts.Organizations.Requests;

public record InviteUserRequest(
    string Email,
    string Role = "Member"
);
