using System.Globalization;
using System.Security.Claims;
using System.Threading.RateLimiting;
using HospitalAI.Shared.Infrastructure.Http;
using HospitalAI.Shared.Kernel;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace HospitalAI.Shared.Infrastructure.RateLimiting;

public sealed record RateLimitSettings
{
    public int PerUserPerMinute { get; init; } = 300;
    public int AiPerUserPerMinute { get; init; } = 10;
    public int LoginPerAddressPerMinute { get; init; } = 30;
    public int LoginPerAccountPerFiveMinutes { get; init; } = 10;

    public RequestLimit LoginPerAccount => new(LoginPerAccountPerFiveMinutes, TimeSpan.FromMinutes(5));

    public static RateLimitSettings From(IConfiguration configuration)
    {
        var settings = configuration.GetSection("RateLimits").Get<RateLimitSettings>() ?? new RateLimitSettings();
        return settings is { PerUserPerMinute: > 0, AiPerUserPerMinute: > 0, LoginPerAddressPerMinute: > 0, LoginPerAccountPerFiveMinutes: > 0 }
            ? settings
            : throw new InvalidOperationException("Every value in RateLimits must be at least 1.");
    }
}

public static class RateLimitPolicies
{
    public const string Ai = "ai";
    public const string Login = "login";
}

public static class RateLimitingExtensions
{
    public static readonly Error TooManyRequests =
        Error.TooManyRequests("rate_limited", "Too many requests. Wait a moment and try again.");

    public static IServiceCollection AddSharedRateLimiting(this IServiceCollection services, IConfiguration configuration)
    {
        var settings = RateLimitSettings.From(configuration);
        services.AddSingleton(settings);
        services.AddSingleton<RequestLimiter>();
        return services.AddRateLimiter(options =>
        {
            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(
                context => Partition(context, "all", UserOrAddress(context), settings.PerUserPerMinute));
            options.AddPolicy(
                RateLimitPolicies.Ai,
                context => Partition(context, RateLimitPolicies.Ai, UserOrAddress(context), settings.AiPerUserPerMinute));
            options.AddPolicy(
                RateLimitPolicies.Login,
                context => Partition(context, RateLimitPolicies.Login, context.ClientAddress(), settings.LoginPerAddressPerMinute));
            options.OnRejected = async (rejected, _) =>
            {
                rejected.Lease.TryGetMetadata(MetadataName.RetryAfter, out var wait);
                await rejected.HttpContext.TooManyRequestsResult(wait).ExecuteAsync(rejected.HttpContext);
            };
        });
    }

    public static string ClientAddress(this HttpContext context) => context.Connection.RemoteIpAddress?.ToString() ?? "unknown";

    public static IResult TooManyRequestsResult(this HttpContext context, TimeSpan wait)
    {
        context.Response.Headers.RetryAfter = Math.Ceiling(wait.TotalSeconds).ToString(CultureInfo.InvariantCulture);
        return Result.Failure(TooManyRequests).ToHttpResult();
    }

    private static string UserOrAddress(HttpContext context) =>
        context.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? context.ClientAddress();

    private static RateLimitPartition<string> Partition(HttpContext context, string policy, string caller, int perMinute)
    {
        var limiter = context.RequestServices.GetRequiredService<RequestLimiter>();
        return RateLimitPartition.Get(
            $"{policy}:{caller}", key => new SharedRateLimiter(limiter, key, new RequestLimit(perMinute, TimeSpan.FromMinutes(1))));
    }
}
