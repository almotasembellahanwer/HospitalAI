using Npgsql;
using Testcontainers.PostgreSql;

namespace HospitalAI.Modules.Identity.Tests;

/// <summary>Starts a Postgres container, or uses the server in HOSPITALAI_TEST_POSTGRES when Docker isn't available.</summary>
public sealed class PostgresFixture : IAsyncLifetime
{
    private static readonly string? ExternalServer = Environment.GetEnvironmentVariable("HOSPITALAI_TEST_POSTGRES");

    private readonly PostgreSqlContainer? _container =
        string.IsNullOrEmpty(ExternalServer) ? new PostgreSqlBuilder("pgvector/pgvector:pg17").Build() : null;

    private string ServerConnectionString => _container?.GetConnectionString() ?? ExternalServer!;

    public async ValueTask InitializeAsync()
    {
        if (_container is not null)
        {
            await _container.StartAsync();
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_container is not null)
        {
            await _container.DisposeAsync();
        }
    }

    public async Task<string> CreateDatabaseAsync()
    {
        var name = $"db_{Guid.NewGuid():N}";
        await using var connection = new NpgsqlConnection(ServerConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand($"CREATE DATABASE {name}", connection);
        await command.ExecuteNonQueryAsync();
        return new NpgsqlConnectionStringBuilder(ServerConnectionString) { Database = name }.ConnectionString;
    }
}
