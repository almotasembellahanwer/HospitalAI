using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;

namespace HospitalAI.Host;

internal static class LoadBalancing
{
    private const string KeysPath = "DataProtection:KeysPath";
    private const string TrustedNetwork = "LoadBalancer:TrustedNetwork";

    public static void AddLoadBalancing(this IServiceCollection services, IConfiguration configuration)
    {
        var protection = services.AddDataProtection().SetApplicationName("HospitalAI");
        if (configuration[KeysPath] is { Length: > 0 } path)
        {
            protection.PersistKeysToFileSystem(new DirectoryInfo(path));
        }

        if (configuration[TrustedNetwork] is { Length: > 0 } network)
        {
            var trusted = System.Net.IPNetwork.Parse(network);
            services.Configure<ForwardedHeadersOptions>(options =>
            {
                options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
                options.KnownProxies.Clear();
                options.KnownIPNetworks.Clear();
                options.KnownIPNetworks.Add(trusted);
            });
        }
    }

    public static void UseLoadBalancerHeaders(this WebApplication app)
    {
        if (app.Configuration[TrustedNetwork] is { Length: > 0 })
        {
            app.UseForwardedHeaders();
        }
    }

    public static void CreateSharedKeys(this WebApplication app) =>
        app.Services.GetRequiredService<IDataProtectionProvider>().CreateProtector("startup").Protect("key");
}
