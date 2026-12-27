using HospitalAI.Modules.Copilot.Domain;

namespace HospitalAI.Modules.Copilot.Application;

public interface IAiSettingsRepository
{
    Task<AiSettings> GetAsync(CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}

public interface IAiSettingsReadModel
{
    Task<AiSettingsDto> GetAsync(CancellationToken cancellationToken);
}

public interface IAiAuditWriter
{
    Task WriteAsync(AiAuditLog entry, CancellationToken cancellationToken);
}

public sealed record AiSettingsDto(string Provider, string Model, Guid? UpdatedById, DateTimeOffset UpdatedAt);
