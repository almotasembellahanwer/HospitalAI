using HospitalAI.Modules.Clinical.Application;
using HospitalAI.Modules.Clinical.Contracts;
using HospitalAI.Shared.Infrastructure.Cqrs;
using HospitalAI.Shared.Infrastructure.Modules;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Npgsql;
using System.Net.Sockets;

namespace HospitalAI.Modules.Clinical.Infrastructure;

public sealed class ClinicalModule : IModule
{
    private const string ConnectionStringName = "Default";

    public string Id => "clinical";

    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString(ConnectionStringName);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                $"Connection string '{ConnectionStringName}' is not configured. Set ConnectionStrings:{ConnectionStringName} in user-secrets or the environment.");
        }

        services.AddDbContext<ClinicalDbContext>(options => options.UseNpgsql(
            connectionString,
            npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", ClinicalDbContext.Schema)));
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<IVisitRepository, VisitRepository>();
        services.AddScoped<IVisitReadModel, VisitReadModel>();
        services.AddScoped<IClinicalModule, ClinicalModuleApi>();
        services.AddCqrsHandlers(typeof(IVisitRepository).Assembly);
    }

    public async Task InitializeAsync(IServiceProvider services, IWebHostEnvironment environment, CancellationToken cancellationToken)
    {
        if (!environment.IsDevelopment())
        {
            return;
        }

        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<ClinicalDbContext>();

        try
        {
            await db.Database.MigrateAsync(cancellationToken);
        }
        catch (NpgsqlException exception) when (exception.InnerException is SocketException or IOException or TimeoutException)
        {
            throw new InvalidOperationException(
                "Cannot reach the PostgreSQL database to apply the clinical migration. Check ConnectionStrings:Default and that the database is running.",
                exception);
        }
    }
}
