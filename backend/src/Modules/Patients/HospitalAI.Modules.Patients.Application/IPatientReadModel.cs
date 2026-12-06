using HospitalAI.Modules.Patients.Contracts;

namespace HospitalAI.Modules.Patients.Application;

public interface IPatientReadModel
{
    Task<PatientDto?> FindByIdAsync(Guid id, CancellationToken cancellationToken);

    Task<ClinicalContextSource?> FindClinicalContextSourceAsync(Guid id, CancellationToken cancellationToken);
}

public sealed record ClinicalContextSource(
    DateOnly DateOfBirth,
    string Sex,
    IReadOnlyList<string> Allergies,
    IReadOnlyList<string> ChronicConditions);
