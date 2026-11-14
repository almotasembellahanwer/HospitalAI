using System.Reflection;
using FluentValidation;
using HospitalAI.Shared.Kernel;
using Microsoft.Extensions.DependencyInjection;

namespace HospitalAI.Shared.Infrastructure.Cqrs;

public static class CqrsServiceCollectionExtensions
{
    /// <summary>
    /// Registers a module's command/query handlers and validators.
    /// Handlers and validators are internal to their module, so non-public types are included.
    /// </summary>
    public static IServiceCollection AddCqrsHandlers(this IServiceCollection services, Assembly assembly)
    {
        services.Scan(scan => scan
            .FromAssemblies(assembly)
            .AddClasses(c => c.AssignableToAny(
                    typeof(ICommandHandler<>), typeof(ICommandHandler<,>), typeof(IQueryHandler<,>)),
                publicOnly: false)
            .AsImplementedInterfaces()
            .WithScopedLifetime());

        services.AddValidatorsFromAssembly(assembly, includeInternalTypes: true);
        return services;
    }

    /// <summary>
    /// Wraps every registered handler with validation. Call once, after all modules have registered.
    /// </summary>
    public static IServiceCollection AddCqrsValidation(this IServiceCollection services)
    {
        services.TryDecorate(typeof(ICommandHandler<>), typeof(ValidatingCommandHandler<>));
        services.TryDecorate(typeof(ICommandHandler<,>), typeof(ValidatingCommandHandler<,>));
        services.TryDecorate(typeof(IQueryHandler<,>), typeof(ValidatingQueryHandler<,>));
        return services;
    }
}
