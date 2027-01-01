using HospitalAI.Modules.Copilot.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace HospitalAI.Modules.Copilot.Tests;

public sealed class DefaultModelMigrationTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task An_untouched_default_moves_to_unsloth_and_back()
    {
        await using var db = await CreateAtInitialVersionAsync();
        var migrator = db.GetService<IMigrator>();

        await migrator.MigrateAsync("UseUnslothByDefault", Ct);
        Assert.Equal(("unsloth", "unsloth/Qwen3.5-4B-GGUF"), await ActiveModelAsync(db));

        await migrator.MigrateAsync("InitialCopilot", Ct);
        Assert.Equal(("ollama", "qwen2.5:7b"), await ActiveModelAsync(db));
    }

    [Theory]
    [InlineData("other:1b")]
    [InlineData("qwen2.5:7b")]
    public async Task A_model_chosen_by_an_admin_is_kept(string model)
    {
        await using var db = await CreateAtInitialVersionAsync();
        var adminId = Guid.NewGuid();
        await db.AiSettings.ExecuteUpdateAsync(
            s => s.SetProperty(x => x.Model, model).SetProperty(x => x.UpdatedById, adminId), Ct);

        await db.GetService<IMigrator>().MigrateAsync("UseUnslothByDefault", Ct);

        Assert.Equal(("ollama", model), await ActiveModelAsync(db));
    }

    private async Task<CopilotDbContext> CreateAtInitialVersionAsync()
    {
        var options = new DbContextOptionsBuilder<CopilotDbContext>()
            .UseNpgsql(await postgres.CreateDatabaseAsync(), npgsql => npgsql.UseVector())
            .Options;
        var db = new CopilotDbContext(options);
        await db.GetService<IMigrator>().MigrateAsync("InitialCopilot", Ct);
        return db;
    }

    private static async Task<(string Provider, string Model)> ActiveModelAsync(CopilotDbContext db)
    {
        var settings = await db.AiSettings.AsNoTracking().SingleAsync(Ct);
        return (settings.Provider, settings.Model);
    }
}