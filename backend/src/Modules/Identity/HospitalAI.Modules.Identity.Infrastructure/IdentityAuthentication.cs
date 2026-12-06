using System.Security.Claims;
using HospitalAI.Modules.Identity.Application;
using HospitalAI.Modules.Identity.Contracts;
using HospitalAI.Shared.Kernel;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace HospitalAI.Modules.Identity.Infrastructure;

internal static class IdentityAuthentication
{
    public const string CookieName = ".HospitalAI.Auth";
    public static readonly TimeSpan CookieLifetime = TimeSpan.FromHours(8);

    public static void Add(IServiceCollection services)
    {
        services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
            .AddCookie(options =>
            {
                options.Cookie.Name = CookieName;
                options.Cookie.HttpOnly = true;
                options.Cookie.SameSite = SameSiteMode.Strict;
                options.Cookie.MaxAge = CookieLifetime;
                options.ExpireTimeSpan = CookieLifetime;
                options.SlidingExpiration = true;
                options.Events.OnRedirectToLogin = context =>
                {
                    context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                    return Task.CompletedTask;
                };
                options.Events.OnRedirectToAccessDenied = context =>
                {
                    context.Response.StatusCode = StatusCodes.Status403Forbidden;
                    return Task.CompletedTask;
                };
                options.Events.OnValidatePrincipal = ValidatePrincipalAsync;
            });

        services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build())
            .AddPolicy(IdentityPolicies.Admin, policy => policy.RequireRole(IdentityPolicies.Admin))
            .AddPolicy(IdentityPolicies.Doctor, policy => policy.RequireRole(IdentityPolicies.Doctor));
    }

    private static async Task ValidatePrincipalAsync(CookieValidatePrincipalContext context)
    {
        var principal = context.Principal;
        var idClaim = principal?.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!Guid.TryParse(idClaim, out var userId))
        {
            await Reject(context);
            return;
        }

        var query = context.HttpContext.RequestServices
            .GetRequiredService<IQueryHandler<GetCurrentUserQuery, CurrentUserDto>>();
        var result = await query.Handle(new GetCurrentUserQuery(userId), context.HttpContext.RequestAborted);

        if (!result.IsSuccess || result.Value.Role != principal!.FindFirstValue(ClaimTypes.Role))
        {
            await Reject(context);
        }
    }

    private static async Task Reject(CookieValidatePrincipalContext context)
    {
        context.RejectPrincipal();
        await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    }
}
