using HospitalAI.Modules.Copilot.Domain;
using HospitalAI.Modules.Copilot.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using Testcontainers.PostgreSql;

namespace HospitalAI.Modules.Copilot.Tests;

public sealed class PassageMigrationTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_migration_can_run_again_and_be_undone_without_losing_other_data()
    {
        var connectionString = await postgres.CreateDatabaseAsync();
        await using var db = Create(connectionString);
        var migrator = db.GetService<IMigrator>();
        await migrator.MigrateAsync("UseUnslothByDefault", Ct);
        db.AiAuditLogs.Add(AiAuditLog.Create(
            Guid.NewGuid(), Guid.NewGuid(), AiOperation.Summary, "unsloth", "m", 1, null, DateTimeOffset.UnixEpoch));
        await db.SaveChangesAsync(Ct);

        await migrator.MigrateAsync(cancellationToken: Ct);
        await migrator.MigrateAsync(cancellationToken: Ct);
        Assert.True(await HasPassageTableAsync(connectionString));

        await migrator.MigrateAsync("UseUnslothByDefault", Ct);

        Assert.False(await HasPassageTableAsync(connectionString));
        Assert.Equal(1, await db.AiAuditLogs.CountAsync(Ct));
        Assert.Equal(1, await db.AiSettings.CountAsync(Ct));

        await migrator.MigrateAsync(cancellationToken: Ct);
        Assert.True(await HasPassageTableAsync(connectionString));
    }

    [Fact]
    public async Task A_server_without_pgvector_stops_with_a_message_that_names_it()
    {
        await using var withoutPgvector = new PostgreSqlBuilder("postgres:17-alpine").Build();
        await withoutPgvector.StartAsync(Ct);
        var connectionString = withoutPgvector.GetConnectionString();
        await using (var db = Create(connectionString))
        {
            await db.GetService<IMigrator>().MigrateAsync("UseUnslothByDefault", Ct);
        }

        using var ai = new StubAiService();
        await using var host = new CopilotHostFactory(connectionString, "localhost:1,abortConnect=false", ai);

        var failure = Record.Exception(() => host.CreateClient());

        Assert.Contains("\"vector\" extension", failure?.ToString(), StringComparison.Ordinal);
        Assert.False(await HasPassageTableAsync(connectionString));
        await using var after = Create(connectionString);
        Assert.Equal(2, (await after.Database.GetAppliedMigrationsAsync(Ct)).Count());
    }

    private static CopilotDbContext Create(string connectionString) => new(
        new DbContextOptionsBuilder<CopilotDbContext>()
            .UseNpgsql(connectionString, npgsql =>
            {
                npgsql.UseVector();
                npgsql.MigrationsHistoryTable("__EFMigrationsHistory", CopilotDbContext.Schema);
            })
            .Options);

    private static async Task<bool> HasPassageTableAsync(string connectionString)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand("SELECT to_regclass('copilot.\"VisitPassages\"') IS NOT NULL", connection);
        return (bool)(await command.ExecuteScalarAsync(Ct))!;
    }
}
