using HospitalAI.Modules.Patients.Contracts;
using HospitalAI.Modules.Patients.Domain;
using HospitalAI.Shared.Kernel;

namespace HospitalAI.Modules.Patients.Application;

public sealed class PatientsModuleApi(IPatientReadModel patients, TimeProvider time) : IPatientsModule
{
    public async Task<Result<ClinicalContextDto>> GetClinicalContextAsync(Guid patientId, CancellationToken cancellationToken)
    {
        var source = await patients.FindClinicalContextSourceAsync(patientId, cancellationToken);
        if (source is null)
        {
            return PatientErrors.NotFound;
        }

        var today = DateOnly.FromDateTime(time.GetLocalNow().DateTime);
        return new ClinicalContextDto(
            Patient.AgeYearsOn(source.DateOfBirth, today),
            source.Sex,
            source.Allergies,
            source.ChronicConditions);
    }
}
