using HospitalAI.Modules.Patients.Contracts;

namespace HospitalAI.Modules.Patients.Application;

public interface IPatientReadModel
{
    Task<PatientDto?> FindByIdAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Case-insensitive "contains" on full name and MRN. An empty search matches everyone.</summary>
    Task<(IReadOnlyList<PatientListItemDto> Items, int Total)> SearchAsync(
        string search, int skip, int take, CancellationToken cancellationToken);

    Task<ClinicalContextSource?> FindClinicalContextSourceAsync(Guid id, CancellationToken cancellationToken);
}

public sealed record ClinicalContextSource(
    DateOnly DateOfBirth,
    string Sex,
    IReadOnlyList<string> Allergies,
    IReadOnlyList<string> ChronicConditions);
