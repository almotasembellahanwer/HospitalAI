using HospitalAI.Shared.Kernel;

namespace HospitalAI.Modules.Patients.Contracts;

public interface IPatientsModule
{
    Task<Result<ClinicalContextDto>> GetClinicalContextAsync(Guid patientId, CancellationToken cancellationToken);
}
