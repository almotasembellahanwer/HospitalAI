using HospitalAI.Modules.Clinical.Contracts;
using HospitalAI.Modules.Clinical.Domain;
using HospitalAI.Shared.Kernel;

namespace HospitalAI.Modules.Clinical.Application;

public sealed class ClinicalModuleApi(IVisitReadModel visits) : IClinicalModule
{
    public async Task<Result<DraftSourceDto>> GetDraftSourceAsync(Guid visitId, Guid doctorId, CancellationToken cancellationToken)
    {
        var visit = await visits.FindAsync(visitId, cancellationToken);
        if (visit is null)
        {
            return VisitErrors.NotFound;
        }

        if (visit.DoctorId != doctorId)
        {
            return VisitErrors.NotOwner;
        }

        return visit.Status == nameof(VisitStatus.Signed)
            ? VisitErrors.AlreadySigned
            : new DraftSourceDto(visit.PatientId, visit.RawNotes);
    }

    public Task<IReadOnlyList<SignedVisitDto>> GetRecentSignedVisitsAsync(Guid patientId, int count, CancellationToken cancellationToken) =>
        visits.ListRecentSignedAsync(patientId, count, cancellationToken);

    public Task<IReadOnlyList<Guid>> GetSignedVisitIdsAsync(Guid patientId, CancellationToken cancellationToken) =>
        visits.ListSignedIdsAsync(patientId, cancellationToken);

    public Task<IReadOnlyList<SignedVisitRefDto>> ListSignedVisitsAsync(int skip, int take, CancellationToken cancellationToken) =>
        visits.ListSignedAsync(skip, take, cancellationToken);

    public Task<IReadOnlyList<SignedVisitTextDto>> GetSignedVisitsAsync(
        Guid patientId, IReadOnlyCollection<Guid> visitIds, CancellationToken cancellationToken) =>
        visits.ListSignedTextAsync(patientId, visitIds, cancellationToken);
}
