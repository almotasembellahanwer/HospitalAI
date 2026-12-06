using System.Globalization;
using HospitalAI.Modules.Patients.Contracts;
using HospitalAI.Modules.Patients.Domain;

namespace HospitalAI.Modules.Patients.Tests;

public class PatientDomainTests
{
    [Theory]
    [InlineData("2000-06-15", "2026-06-15", 26)]
    [InlineData("2000-06-16", "2026-06-15", 25)]
    [InlineData("2000-06-14", "2026-06-15", 26)]
    [InlineData("2026-06-15", "2026-06-15", 0)]
    [InlineData("1906-06-15", "2026-06-15", 120)]
    [InlineData("2000-02-29", "2026-02-28", 26)]
    [InlineData("2000-02-29", "2026-02-27", 25)]
    public void Age_in_whole_years_counts_the_birthday_on_the_day(string dateOfBirth, string today, int expected) =>
        Assert.Equal(expected, Patient.AgeYearsOn(DateOnly.Parse(dateOfBirth, CultureInfo.InvariantCulture), DateOnly.Parse(today, CultureInfo.InvariantCulture)));

    [Theory]
    [InlineData(1, "MRN-000001")]
    [InlineData(42, "MRN-000042")]
    [InlineData(1234567, "MRN-1234567")]
    public void Mrn_is_formatted_with_six_digits(long number, string expected) =>
        Assert.Equal(expected, Patient.FormatMrn(number));

    [Fact]
    public void Clinical_context_exposes_no_identifying_member()
    {
        var members = typeof(ClinicalContextDto).GetProperties().Select(p => p.Name).Order().ToArray();

        Assert.Equal(["AgeYears", "Allergies", "ChronicConditions", "Sex"], members);
    }

    [Fact]
    public void Patients_contract_exposes_only_the_clinical_context_call()
    {
        var methods = typeof(IPatientsModule).GetMethods().Select(m => m.Name).ToArray();

        Assert.Equal(["GetClinicalContextAsync"], methods);
    }
}
