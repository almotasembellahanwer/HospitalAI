using HospitalAI.Modules.Patients.Application;
using HospitalAI.Modules.Patients.Contracts;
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

namespace HospitalAI.Modules.Patients.Infrastructure;

public sealed class PatientsModule : IModule
{
    private const string ConnectionStringName = "Default";

    public string Id => "patients";

    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString(ConnectionStringName);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                $"Connection string '{ConnectionStringName}' is not configured. Set ConnectionStrings:{ConnectionStringName} in user-secrets or the environment.");
        }

        services.AddDbContext<PatientsDbContext>(options => options.UseNpgsql(
            connectionString,
            npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", PatientsDbContext.Schema)));
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<IPatientRepository, PatientRepository>();
        services.AddScoped<IPatientReadModel, PatientReadModel>();
        services.AddScoped<IPatientsModule, PatientsModuleApi>();
        services.AddCqrsHandlers(typeof(IPatientRepository).Assembly);
    }

    public async Task InitializeAsync(IServiceProvider services, IWebHostEnvironment environment, CancellationToken cancellationToken)
    {
        if (!environment.IsDevelopment())
        {
            return;
        }

        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<PatientsDbContext>();

        try
        {
            await db.Database.MigrateAsync(cancellationToken);
        }
        catch (NpgsqlException exception) when (exception.InnerException is SocketException or IOException or TimeoutException)
        {
            throw new InvalidOperationException(
                "Cannot reach the PostgreSQL database to apply the patients migration. Check ConnectionStrings:Default and that the database is running.",
                exception);
        }
    }
}
