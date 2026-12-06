using HospitalAI.Modules.Identity.Application;
using HospitalAI.Shared.Infrastructure.Cqrs;
using HospitalAI.Shared.Infrastructure.Modules;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Npgsql;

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
        services.AddScoped<IdentitySeeder>();
        services.AddCqrsHandlers(typeof(IPasswordHasher).Assembly);
    }

    public async Task InitializeAsync(IServiceProvider services, IWebHostEnvironment environment, CancellationToken cancellationToken)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();

        try
        {
            await db.Database.MigrateAsync(cancellationToken);
        }
        catch (NpgsqlException exception)
        {
            throw new InvalidOperationException(
                "Cannot reach the PostgreSQL database to apply the identity migration. Check ConnectionStrings:Default and that the database is running.",
                exception);
        }

        if (environment.IsDevelopment())
        {
            await scope.ServiceProvider.GetRequiredService<IdentitySeeder>().SeedAsync(cancellationToken);
        }
    }
}
