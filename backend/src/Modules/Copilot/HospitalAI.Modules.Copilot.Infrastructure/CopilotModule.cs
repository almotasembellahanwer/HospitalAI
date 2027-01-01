using HospitalAI.Modules.Copilot.Application;
using HospitalAI.Shared.Infrastructure.Cqrs;
using HospitalAI.Shared.Infrastructure.Modules;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;
using System.Net.Sockets;

namespace HospitalAI.Modules.Copilot.Infrastructure;

public sealed class CopilotModule : IModule
{
    private const string ConnectionStringName = "Default";
    // Not "localhost": uvicorn listens on IPv4 only, and Windows spends about 2s trying IPv6 first.
    private const string DefaultAiServiceUrl = "http://127.0.0.1:8000";
    private const string DefaultEmbeddingModel = "bge-m3";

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
            npgsql =>
            {
                npgsql.MigrationsHistoryTable("__EFMigrationsHistory", CopilotDbContext.Schema);
                npgsql.UseVector();
            }));
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<IAiSettingsRepository, AiSettingsRepository>();
        services.AddScoped<IAiSettingsReadModel, AiSettingsReadModel>();
        services.AddScoped<IAiAuditWriter, AiAuditWriter>();
        services.AddScoped<IPassageIndex, PassageIndex>();
        services.AddScoped<VisitIndexer>();
        var embeddingModel = configuration["AiService:EmbeddingModel"];
        services.AddSingleton(new EmbeddingSettings(
            string.IsNullOrWhiteSpace(embeddingModel) ? DefaultEmbeddingModel : embeddingModel));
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

        var indexing = VisitIndexOptions.From(configuration);
        if (indexing.Enabled)
        {
            services.AddSingleton(indexing);
            services.AddSingleton<RedisVisitIndexLock>();
            services.AddHostedService<VisitIndexWorker>();
        }

        void ConfigureAiService(HttpClient client)
        {
            client.BaseAddress = new Uri(configuration["AiService:BaseUrl"] ?? DefaultAiServiceUrl);
            client.Timeout = AiServiceTimeout;
            client.DefaultRequestHeaders.Add(AiServiceClient.ApiKeyHeader, configuration["AiService:ApiKey"]);
        }

        AiServiceResilience.Add(services.AddHttpClient<IAiClient, AiServiceClient>(ConfigureAiService), configuration);
        AiServiceResilience.Add(services.AddHttpClient<IEmbeddingClient, AiServiceClient>(ConfigureAiService), configuration);
        services.AddCqrsHandlers(typeof(IAiSettingsRepository).Assembly);
    }

    public async Task InitializeAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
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
        catch (PostgresException exception) when (exception.MessageText.Contains("\"vector\"", StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                "Cannot create the PostgreSQL \"vector\" extension for the copilot migration. Use a server that has pgvector, " +
                "such as the pgvector/pgvector:pg17 image, and a user that may create extensions.",
                exception);
        }
    }
}
