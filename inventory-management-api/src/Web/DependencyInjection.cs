using System.Security.Claims;
using Inventory_Management.Application.Common.Interfaces;
using Inventory_Management.Infrastructure.Data;
using Inventory_Management.Web.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection.Users;
using Microsoft.Extensions.DependencyInjection.Users.Commands.SyncCurrentUser;


namespace Microsoft.Extensions.DependencyInjection;

public static class DependencyInjection
{
    public static IServiceCollection AddWebServices(this IServiceCollection services)
    {
        services.AddDatabaseDeveloperPageExceptionFilter();

        services.AddScoped<IUser, CurrentUser>();
        services.AddScoped<ICurrentUserAccess, CurrentUserAccess>();
        services.AddScoped<IIdentityService, IdentityService>();

        services.AddHttpContextAccessor();

        services.AddHealthChecks()
            .AddDbContextCheck<ApplicationDbContext>();

        services.AddExceptionHandler<CustomExceptionHandler>();
        
        //need this to use Controllers
        services.AddControllers();
        
        // Customise default API behaviour
        services.Configure<ApiBehaviorOptions>(options =>
            options.SuppressModelStateInvalidFilter = true);

        services.AddEndpointsApiExplorer();

        services.AddOpenApiDocument((configure, sp) =>
        {
            configure.Title = "Inventory_Management API";

        });

        return services;
    }

    public static IServiceCollection AddAuth0(this IServiceCollection services, IConfiguration configuration)
    {
        var domain = configuration["Auth0:Domain"];
        var audience = configuration["Auth0:Audience"];
        Guard.Against.NullOrEmpty(domain, message: "Configuration 'Auth0:Domain' not found.");
        Guard.Against.NullOrEmpty(audience, message: "Configuration 'Auth0:Audience' not found.");

        // Auth0 is the only login, so its JWT bearer scheme is the default for every [Authorize].
        services.AddAuthentication(Auth0Defaults.AuthenticationScheme)
            .AddJwtBearer(Auth0Defaults.AuthenticationScheme, options =>
            {
                options.Authority = $"https://{domain}/";
                options.Audience = audience;
                options.TokenValidationParameters.RoleClaimType = Auth0Defaults.RoleClaimType;
                options.Events = new JwtBearerEvents { OnTokenValidated = ApplyRoleFromDatabase };
            });

        // Any Auth0 login, with or without a role: for endpoints a new user needs, like /api/users/me.
        services.AddAuthorization(options =>
            options.AddPolicy(Auth0Defaults.UserPolicy, policy => policy.RequireAuthenticatedUser()));

        services.Configure<UsersOptions>(configuration.GetSection(UsersOptions.SectionName));

        return services;
    }

    // Auth0 only says who the caller is. Their role and warehouses come from our Users table,
    // so a change on the Users page applies to the next request, without logging in again.
    private static async Task ApplyRoleFromDatabase(TokenValidatedContext context)
    {
        var identity = (ClaimsIdentity)context.Principal!.Identity!;

        // JwtBearer maps "sub" to NameIdentifier.
        var auth0UserId = identity.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (string.IsNullOrEmpty(auth0UserId))
        {
            context.Fail("The access token has no sub claim.");
            return;
        }

        var sender = context.HttpContext.RequestServices.GetRequiredService<ISender>();
        var user = await sender.Send(new SyncCurrentUserCommand(
            auth0UserId,
            identity.FindFirst(Auth0Defaults.EmailClaimType)?.Value,
            identity.FindFirst(Auth0Defaults.NameClaimType)?.Value), context.HttpContext.RequestAborted);

        // Read by CurrentUserAccess for the warehouse checks in the handlers.
        context.HttpContext.Items[typeof(SyncedUser)] = user;

        // Ignore any role the token carries (e.g. from an older Auth0 Action) and use ours,
        // so [Authorize(Roles = ...)] on the controllers checks the database role.
        foreach (var claim in identity.FindAll(identity.RoleClaimType).ToList())
            identity.RemoveClaim(claim);
        if (user.Role is not null)
            identity.AddClaim(new Claim(identity.RoleClaimType, user.Role));
    }
}
