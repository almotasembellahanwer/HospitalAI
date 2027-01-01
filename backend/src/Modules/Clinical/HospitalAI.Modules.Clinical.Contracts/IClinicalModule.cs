using HospitalAI.Shared.Kernel;

namespace HospitalAI.Modules.Clinical.Contracts;

public interface IClinicalModule
{
    /// <summary>Raw notes to draft from. Fails unless the visit is an unsigned note owned by the doctor.</summary>
    Task<Result<DraftSourceDto>> GetDraftSourceAsync(Guid visitId, Guid doctorId, CancellationToken cancellationToken);

    /// <summary>The patient's signed visits, newest first.</summary>
    Task<IReadOnlyList<SignedVisitDto>> GetRecentSignedVisitsAsync(Guid patientId, int count, CancellationToken cancellationToken);

    Task<IReadOnlyList<Guid>> GetSignedVisitIdsAsync(Guid patientId, CancellationToken cancellationToken);

    Task<IReadOnlyList<SignedVisitRefDto>> ListSignedVisitsAsync(int skip, int take, CancellationToken cancellationToken);

    Task<IReadOnlyList<SignedVisitTextDto>> GetSignedVisitsAsync(
        Guid patientId, IReadOnlyCollection<Guid> visitIds, CancellationToken cancellationToken);
}

public sealed record DraftSourceDto(Guid PatientId, string RawNotes);

public sealed record SignedVisitDto(DateOnly Date, string Assessment, string Plan);

public sealed record SignedVisitRefDto(Guid VisitId, Guid PatientId);

public sealed record SignedVisitTextDto(
    Guid Id, DateOnly Date, string Subjective, string Objective, string Assessment, string Plan);
