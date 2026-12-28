using HospitalAI.Modules.Patients.Application;
using Microsoft.EntityFrameworkCore;

namespace HospitalAI.Modules.Patients.Infrastructure;

internal sealed class PatientReadModel(PatientsDbContext db) : IPatientReadModel
{
    private const string LikeEscape = "!";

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
                row.CreatedAt,
                row.Version);
    }

    public async Task<(IReadOnlyList<PatientListItemDto> Items, int Total)> SearchAsync(
        string search, int skip, int take, CancellationToken cancellationToken)
    {
        var matches = db.Patients.AsNoTracking();
        if (search.Length > 0)
        {
            var pattern = $"%{EscapeLike(search)}%";
            matches = matches.Where(p =>
                EF.Functions.ILike(p.FirstName + " " + p.LastName, pattern, LikeEscape) ||
                EF.Functions.ILike(p.Mrn, pattern, LikeEscape));
        }

        var total = await matches.CountAsync(cancellationToken);
        var rows = await matches
            .OrderBy(p => p.LastName).ThenBy(p => p.FirstName).ThenBy(p => p.Id)
            .Skip(skip)
            .Take(take)
            .Select(p => new { p.Id, p.Mrn, p.FirstName, p.LastName, p.DateOfBirth, p.Sex })
            .ToListAsync(cancellationToken);

        return ([.. rows.Select(p => new PatientListItemDto(p.Id, p.Mrn, p.FirstName, p.LastName, p.DateOfBirth, p.Sex.ToString()))], total);
    }

    private static string EscapeLike(string value) =>
        value.Replace("!", "!!", StringComparison.Ordinal)
            .Replace("%", "!%", StringComparison.Ordinal)
            .Replace("_", "!_", StringComparison.Ordinal);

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
