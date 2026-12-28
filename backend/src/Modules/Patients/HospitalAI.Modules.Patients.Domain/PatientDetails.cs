namespace HospitalAI.Modules.Patients.Domain;

public sealed record PatientDetails(
    string FirstName,
    string LastName,
    DateOnly DateOfBirth,
    Sex Sex,
    string? Phone,
    IReadOnlyList<string> Allergies,
    IReadOnlyList<string> ChronicConditions);
