using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using StackExchange.Redis;

namespace HospitalAI.Shared.Infrastructure.Redis;

public static class RedisServiceCollectionExtensions
{
    private const string DefaultConnectionString = "127.0.0.1:6379";
    private const int CommandTimeoutMilliseconds = 2000;

    public static IServiceCollection AddRedis(this IServiceCollection services, IConfiguration configuration)
    {
        var options = ConfigurationOptions.Parse(configuration.GetConnectionString("Redis") ?? DefaultConnectionString);
        options.AbortOnConnectFail = false;
        options.BacklogPolicy = BacklogPolicy.FailFast;
        options.AsyncTimeout = CommandTimeoutMilliseconds;
        return services.AddSingleton<IConnectionMultiplexer>(_ => ConnectionMultiplexer.Connect(options));
    }
}
