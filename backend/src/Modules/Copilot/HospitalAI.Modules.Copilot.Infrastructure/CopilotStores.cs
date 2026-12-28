using HospitalAI.Modules.Copilot.Application;
using HospitalAI.Modules.Copilot.Domain;
using Microsoft.EntityFrameworkCore;

namespace HospitalAI.Modules.Copilot.Infrastructure;

internal sealed class AiSettingsRepository(CopilotDbContext db) : IAiSettingsRepository
{
    public Task<AiSettings> GetAsync(CancellationToken cancellationToken) => db.AiSettings.SingleAsync(cancellationToken);

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        foreach (var settings in db.ChangeTracker.Entries<AiSettings>())
        {
            settings.State = EntityState.Modified;
        }

        return db.SaveChangesAsync(cancellationToken);
    }
}

internal sealed class AiSettingsReadModel(CopilotDbContext db) : IAiSettingsReadModel
{
    public Task<AiSettingsDto> GetAsync(CancellationToken cancellationToken) =>
        db.AiSettings
            .AsNoTracking()
            .Select(s => new AiSettingsDto(s.Provider, s.Model, s.UpdatedById, s.UpdatedAt))
            .SingleAsync(cancellationToken);
}

internal sealed class AiAuditWriter(CopilotDbContext db) : IAiAuditWriter
{
    public Task WriteAsync(AiAuditLog entry, CancellationToken cancellationToken)
    {
        db.AiAuditLogs.Add(entry);
        return db.SaveChangesAsync(cancellationToken);
    }
}
