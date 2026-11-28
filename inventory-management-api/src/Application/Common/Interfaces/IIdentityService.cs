namespace Inventory_Management.Application.Common.Interfaces;

// Who the caller is and what they may do, for the MediatR pipeline behaviours.
// Users sign up and sign in through Auth0, so there is no create or delete here.
public interface IIdentityService
{
    Task<string?> GetUserNameAsync(string userId);

    Task<bool> IsInRoleAsync(string userId, string role);

    Task<bool> AuthorizeAsync(string userId, string policyName);
}
