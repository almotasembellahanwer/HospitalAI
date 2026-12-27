using System.Security.Claims;

namespace HospitalAI.Shared.Infrastructure.Http;

public static class ClaimsPrincipalExtensions
{
    /// <summary>The signed-in user's id. Only valid on endpoints that require authentication.</summary>
    public static Guid UserId(this ClaimsPrincipal user) => Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
}
