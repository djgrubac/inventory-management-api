namespace Inventory_Management.Web.Infrastructure;

public static class Auth0Defaults
{
    // The API's only (and default) authentication scheme: Auth0 access tokens as JWT bearer tokens.
    public const string AuthenticationScheme = "Auth0";

    public const string UserPolicy = "Auth0User";

    // Role claim the API adds from the Users table after validating an Auth0 token.
    public const string RoleClaimType = "https://inventory-management-api/roles";

    // Custom claims the Auth0 post-login Action puts on the access token.
    public const string EmailClaimType = "https://inventory-management-api/email";
    public const string NameClaimType = "https://inventory-management-api/name";
}
