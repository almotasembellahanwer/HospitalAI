using HospitalAI.Shared.Kernel;

namespace HospitalAI.Modules.Patients.Application;

public sealed record GetPatientQuery(Guid PatientId) : IQuery<PatientDto>;

internal sealed class GetPatientQueryHandler(IPatientReadModel patients) : IQueryHandler<GetPatientQuery, PatientDto>
{
    public async Task<Result<PatientDto>> Handle(GetPatientQuery query, CancellationToken cancellationToken)
    {
        var patient = await patients.FindByIdAsync(query.PatientId, cancellationToken);
        return patient is null ? PatientErrors.NotFound : patient;
    }
}
