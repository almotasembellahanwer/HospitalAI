using HospitalAI.Modules.Copilot.Application;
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

namespace HospitalAI.Modules.Copilot.Infrastructure;

public sealed class CopilotModule : IModule
{
    private const string ConnectionStringName = "Default";
    // Not "localhost": uvicorn listens on IPv4 only, and Windows spends about 2s trying IPv6 first.
    private const string DefaultAiServiceUrl = "http://127.0.0.1:8000";

    // Longer than the AI service's own 620s limit, so its error code arrives before this gives up.
    private static readonly TimeSpan AiServiceTimeout = TimeSpan.FromSeconds(640);

    public string Id => "copilot";

    public void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString(ConnectionStringName);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                $"Connection string '{ConnectionStringName}' is not configured. Set ConnectionStrings:{ConnectionStringName} in user-secrets or the environment.");
        }

        services.AddDbContext<CopilotDbContext>(options => options.UseNpgsql(
            connectionString,
            npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", CopilotDbContext.Schema)));
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<IAiSettingsRepository, AiSettingsRepository>();
        services.AddScoped<IAiSettingsReadModel, AiSettingsReadModel>();
        services.AddScoped<IAiAuditWriter, AiAuditWriter>();
        services.AddScoped<AiCallRunner>();
        services.AddScoped<PatientSummaries>();
        services.AddSingleton<IAiSummaryCache, RedisAiSummaryCache>();
        services.AddScoped<AiJobProcessor>();
        var jobs = AiJobOptions.From(configuration);
        services.AddSingleton(jobs);
        services.AddSingleton<IAiJobStore, RedisAiJobStore>();
        if (jobs.RunWorker)
        {
            services.AddHostedService<AiJobWorker>();
        }

        services.AddHttpClient<IAiClient, AiServiceClient>(client =>
        {
            client.BaseAddress = new Uri(configuration["AiService:BaseUrl"] ?? DefaultAiServiceUrl);
            client.Timeout = AiServiceTimeout;
            client.DefaultRequestHeaders.Add(AiServiceClient.ApiKeyHeader, configuration["AiService:ApiKey"]);
        });
        services.AddCqrsHandlers(typeof(IAiSettingsRepository).Assembly);
    }

    public async Task InitializeAsync(IServiceProvider services, IWebHostEnvironment environment, CancellationToken cancellationToken)
    {
        if (!environment.IsDevelopment())
        {
            return;
        }

        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<CopilotDbContext>();

        try
        {
            await db.Database.MigrateAsync(cancellationToken);
        }
        catch (NpgsqlException exception) when (exception.InnerException is SocketException or IOException or TimeoutException)
        {
            throw new InvalidOperationException(
                "Cannot reach the PostgreSQL database to apply the copilot migration. Check ConnectionStrings:Default and that the database is running.",
                exception);
        }
    }
}
