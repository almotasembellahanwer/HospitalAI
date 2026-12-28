using HospitalAI.Shared.Kernel;

namespace HospitalAI.Modules.Patients.Domain;

public sealed class Patient : Entity
{
    public const int NameMaxLength = 100;
    public const int PhoneMinLength = 7;
    public const int PhoneMaxLength = 20;
    public const int ListMaxCount = 20;
    public const int ListItemMaxLength = 100;
    public const int MaxAgeYears = 120;
    public const int MrnMaxLength = 20;

    private Patient()
    {
    }

    public string Mrn { get; private set; } = string.Empty;
    public string FirstName { get; private set; } = string.Empty;
    public string LastName { get; private set; } = string.Empty;
    public DateOnly DateOfBirth { get; private set; }
    public Sex Sex { get; private set; }
    public string? Phone { get; private set; }
    public string[] Allergies { get; private set; } = [];
    public string[] ChronicConditions { get; private set; } = [];
    public DateTimeOffset CreatedAt { get; private set; }
    public uint Version { get; private set; }

    public static string FormatMrn(long number) => $"MRN-{number:D6}";

    public static Patient Create(
        long mrnNumber,
        string firstName,
        string lastName,
        DateOnly dateOfBirth,
        Sex sex,
        string? phone,
        IEnumerable<string> allergies,
        IEnumerable<string> chronicConditions,
        DateTimeOffset createdAt) =>
        new()
        {
            Mrn = FormatMrn(mrnNumber),
            FirstName = firstName,
            LastName = lastName,
            DateOfBirth = dateOfBirth,
            Sex = sex,
            Phone = phone,
            Allergies = [.. allergies],
            ChronicConditions = [.. chronicConditions],
            CreatedAt = createdAt,
        };

    public void Update(PatientDetails details)
    {
        FirstName = details.FirstName;
        LastName = details.LastName;
        DateOfBirth = details.DateOfBirth;
        Sex = details.Sex;
        Phone = details.Phone;
        Allergies = [.. details.Allergies];
        ChronicConditions = [.. details.ChronicConditions];
    }

    public static int AgeYearsOn(DateOnly dateOfBirth, DateOnly today)
    {
        var years = today.Year - dateOfBirth.Year;
        return dateOfBirth.AddYears(years) > today ? years - 1 : years;
    }
}
