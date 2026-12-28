namespace HospitalAI.Modules.Patients.Application;

public sealed record PatientDto(
    Guid Id,
    string Mrn,
    string FirstName,
    string LastName,
    DateOnly DateOfBirth,
    string Sex,
    string? Phone,
    IReadOnlyList<string> Allergies,
    IReadOnlyList<string> ChronicConditions,
    DateTimeOffset CreatedAt,
    uint Version);
