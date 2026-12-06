using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace HospitalAI.Shared.Infrastructure.Modules;

public static class ModuleExtensions
{
    public static IReadOnlyList<IModule> AddModules(
        this IServiceCollection services, IConfiguration configuration, IReadOnlyCollection<IModule> modules)
    {
        var duplicate = modules.GroupBy(m => m.Id, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1);
        if (duplicate is not null)
        {
            throw new InvalidOperationException($"Module '{duplicate.Key}' is registered more than once.");
        }

        foreach (var module in modules)
        {
            module.ConfigureServices(services, configuration);
        }

        return [.. modules];
    }

    public static async Task InitializeModulesAsync(
        this WebApplication app, IEnumerable<IModule> modules, CancellationToken cancellationToken = default)
    {
        foreach (var module in modules)
        {
            await module.InitializeAsync(app.Services, app.Environment, cancellationToken);
        }
    }
}
