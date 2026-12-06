namespace HospitalAI.Modules.Patients.Contracts;

public sealed record ClinicalContextDto(
    int AgeYears,
    string Sex,
    IReadOnlyList<string> Allergies,
    IReadOnlyList<string> ChronicConditions);
