using HospitalAI.Modules.Patients.Application;
using Microsoft.EntityFrameworkCore;

namespace HospitalAI.Modules.Patients.Infrastructure;

internal sealed class PatientReadModel(PatientsDbContext db) : IPatientReadModel
{
    public async Task<PatientDto?> FindByIdAsync(Guid id, CancellationToken cancellationToken)
    {
        var row = await db.Patients
            .AsNoTracking()
            .Where(p => p.Id == id)
            .FirstOrDefaultAsync(cancellationToken);

        return row is null
            ? null
            : new PatientDto(
                row.Id,
                row.Mrn,
                row.FirstName,
                row.LastName,
                row.DateOfBirth,
                row.Sex.ToString(),
                row.Phone,
                row.Allergies,
                row.ChronicConditions,
                row.CreatedAt);
    }

    public async Task<ClinicalContextSource?> FindClinicalContextSourceAsync(Guid id, CancellationToken cancellationToken)
    {
        var row = await db.Patients
            .AsNoTracking()
            .Where(p => p.Id == id)
            .Select(p => new { p.DateOfBirth, p.Sex, p.Allergies, p.ChronicConditions })
            .FirstOrDefaultAsync(cancellationToken);

        return row is null
            ? null
            : new ClinicalContextSource(row.DateOfBirth, row.Sex.ToString(), row.Allergies, row.ChronicConditions);
    }
}
