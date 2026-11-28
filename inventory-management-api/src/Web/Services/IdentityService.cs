using System.Security.Claims;
using Inventory_Management.Application.Common.Interfaces;
using Microsoft.AspNetCore.Authorization;

namespace Inventory_Management.Web.Services;

// Answers from the claims of the current request's Auth0 token. Its role claim is the caller's
// database role (ApplyRoleFromDatabase replaces any role the token carries), so these checks match
// [Authorize(Roles = ...)] on the controllers. Any user id other than the caller's gets no name,
// no role and no policy.
public class IdentityService : IIdentityService
{
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly IAuthorizationService _authorizationService;

    public IdentityService(IHttpContextAccessor httpContextAccessor, IAuthorizationService authorizationService)
    {
        _httpContextAccessor = httpContextAccessor;
        _authorizationService = authorizationService;
    }

    public Task<string?> GetUserNameAsync(string userId)
    {
        var caller = Caller(userId);

        return Task.FromResult(caller?.FindFirstValue(Auth0Defaults.NameClaimType)
            ?? caller?.FindFirstValue(Auth0Defaults.EmailClaimType));
    }

    public Task<bool> IsInRoleAsync(string userId, string role) =>
        Task.FromResult(Caller(userId)?.IsInRole(role) == true);

    public async Task<bool> AuthorizeAsync(string userId, string policyName)
    {
        var caller = Caller(userId);
        if (caller is null)
            return false;

        var result = await _authorizationService.AuthorizeAsync(caller, policyName);
        return result.Succeeded;
    }

    // The request's principal when userId is its Auth0 "sub" (mapped to NameIdentifier), else null.
    private ClaimsPrincipal? Caller(string userId)
    {
        var principal = _httpContextAccessor.HttpContext?.User;
        return principal?.FindFirstValue(ClaimTypes.NameIdentifier) == userId ? principal : null;
    }
}
