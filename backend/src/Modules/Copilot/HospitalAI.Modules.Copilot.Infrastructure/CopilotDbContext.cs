using HospitalAI.Modules.Copilot.Domain;
using Microsoft.EntityFrameworkCore;

namespace HospitalAI.Modules.Copilot.Infrastructure;

public sealed class CopilotDbContext(DbContextOptions<CopilotDbContext> options) : DbContext(options)
{
    public const string Schema = "copilot";

    public DbSet<AiSettings> AiSettings => Set<AiSettings>();

    public DbSet<AiAuditLog> AiAuditLogs => Set<AiAuditLog>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.HasPostgresExtension("vector");
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(CopilotDbContext).Assembly);
    }
}
