using HospitalAI.Modules.Clinical.Contracts;

namespace HospitalAI.Modules.Clinical.Application;

public interface IVisitReadModel
{
    Task<VisitDto?> FindAsync(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<VisitListItemDto>> ListForPatientAsync(Guid patientId, CancellationToken cancellationToken);

    Task<IReadOnlyList<SignedVisitDto>> ListRecentSignedAsync(Guid patientId, int count, CancellationToken cancellationToken);

    Task<IReadOnlyList<Guid>> ListSignedIdsAsync(Guid patientId, CancellationToken cancellationToken);

    Task<IReadOnlyList<SignedVisitRefDto>> ListSignedAsync(int skip, int take, CancellationToken cancellationToken);

    Task<IReadOnlyList<SignedVisitTextDto>> ListSignedTextAsync(
        Guid patientId, IReadOnlyCollection<Guid> visitIds, CancellationToken cancellationToken);
}

public sealed record VisitDto(
    Guid Id,
    Guid PatientId,
    Guid DoctorId,
    string RawNotes,
    string Subjective,
    string Objective,
    string Assessment,
    string Plan,
    string Status,
    bool AiDrafted,
    string? AiModel,
    DateTimeOffset CreatedAt,
    DateTimeOffset? SignedAt,
    uint Version);

public sealed record VisitListItemDto(
    Guid Id, Guid DoctorId, string Assessment, string Status, DateTimeOffset CreatedAt, DateTimeOffset? SignedAt);
