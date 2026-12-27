using HospitalAI.Modules.Identity.Application;
using HospitalAI.Modules.Identity.Contracts;
using HospitalAI.Shared.Infrastructure.Cqrs;
using HospitalAI.Shared.Infrastructure.Modules;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Npgsql;
using System.Net.Sockets;

namespace HospitalAI.Modules.Identity.Infrastructure;

public sealed class IdentityModule : IModule
{
    private const string ConnectionStringName = "Default";

    public string Id => "identity";

    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString(ConnectionStringName);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                $"Connection string '{ConnectionStringName}' is not configured. Set ConnectionStrings:{ConnectionStringName} in user-secrets or the environment.");
        }

        services.AddDbContext<IdentityDbContext>(options => options.UseNpgsql(
            connectionString,
            npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", IdentityDbContext.Schema)));
        services.AddSingleton<IPasswordHasher, PasswordHasherAdapter>();
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<UserReadModel>();
        services.AddSingleton<UserCache>();
        services.AddScoped<IUserReadModel, CachedUsers>();
        services.AddScoped<IIdentityModule, IdentityModuleApi>();
        services.AddScoped<IdentitySeeder>();
        IdentityAuthentication.Add(services);
        services.AddCqrsHandlers(typeof(IPasswordHasher).Assembly);
    }

    public async Task InitializeAsync(IServiceProvider services, IWebHostEnvironment environment, CancellationToken cancellationToken)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();

        if (!environment.IsDevelopment())
        {
            return;
        }

        try
        {
            await db.Database.MigrateAsync(cancellationToken);
        }
        catch (NpgsqlException exception) when (exception.InnerException is SocketException or IOException or TimeoutException)
        {
            throw new InvalidOperationException(
                "Cannot reach the PostgreSQL database to apply the identity migration. Check ConnectionStrings:Default and that the database is running.",
                exception);
        }

        await scope.ServiceProvider.GetRequiredService<IdentitySeeder>().SeedAsync(cancellationToken);
    }
}
