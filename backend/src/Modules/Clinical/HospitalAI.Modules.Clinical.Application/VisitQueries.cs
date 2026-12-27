using HospitalAI.Modules.Clinical.Domain;
using HospitalAI.Modules.Patients.Contracts;
using HospitalAI.Shared.Kernel;

namespace HospitalAI.Modules.Clinical.Application;

public sealed record GetVisitQuery(Guid VisitId) : IQuery<VisitDto>;

internal sealed class GetVisitQueryHandler(IVisitReadModel visits) : IQueryHandler<GetVisitQuery, VisitDto>
{
    public async Task<Result<VisitDto>> Handle(GetVisitQuery query, CancellationToken cancellationToken)
    {
        var visit = await visits.FindAsync(query.VisitId, cancellationToken);
        return visit is null ? VisitErrors.NotFound : visit;
    }
}

public sealed record GetPatientVisitsQuery(Guid PatientId) : IQuery<IReadOnlyList<VisitListItemDto>>;

internal sealed class GetPatientVisitsQueryHandler(IVisitReadModel visits, IPatientsModule patients)
    : IQueryHandler<GetPatientVisitsQuery, IReadOnlyList<VisitListItemDto>>
{
    public async Task<Result<IReadOnlyList<VisitListItemDto>>> Handle(GetPatientVisitsQuery query, CancellationToken cancellationToken)
    {
        var patient = await patients.GetClinicalContextAsync(query.PatientId, cancellationToken);
        return patient.IsSuccess
            ? Result<IReadOnlyList<VisitListItemDto>>.Success(await visits.ListForPatientAsync(query.PatientId, cancellationToken))
            : patient.Error!;
    }
}
