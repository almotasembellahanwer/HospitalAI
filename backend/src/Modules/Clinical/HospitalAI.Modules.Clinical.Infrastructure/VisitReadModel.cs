using HospitalAI.Modules.Clinical.Application;
using HospitalAI.Modules.Clinical.Contracts;
using HospitalAI.Modules.Clinical.Domain;
using Microsoft.EntityFrameworkCore;

namespace HospitalAI.Modules.Clinical.Infrastructure;

internal sealed class VisitReadModel(ClinicalDbContext db) : IVisitReadModel
{
    public async Task<VisitDto?> FindAsync(Guid id, CancellationToken cancellationToken)
    {
        var row = await db.VisitNotes.AsNoTracking().FirstOrDefaultAsync(v => v.Id == id, cancellationToken);

        return row is null
            ? null
            : new VisitDto(
                row.Id,
                row.PatientId,
                row.DoctorId,
                row.RawNotes,
                row.Subjective,
                row.Objective,
                row.Assessment,
                row.Plan,
                row.Status.ToString(),
                row.AiDrafted,
                row.AiModel,
                row.CreatedAt,
                row.SignedAt,
                row.Version);
    }

    public async Task<IReadOnlyList<VisitListItemDto>> ListForPatientAsync(Guid patientId, CancellationToken cancellationToken)
    {
        var rows = await db.VisitNotes
            .AsNoTracking()
            .Where(v => v.PatientId == patientId)
            .OrderByDescending(v => v.CreatedAt).ThenByDescending(v => v.Id)
            .Select(v => new { v.Id, v.DoctorId, v.Assessment, v.Status, v.CreatedAt, v.SignedAt })
            .ToListAsync(cancellationToken);

        return [.. rows.Select(v => new VisitListItemDto(v.Id, v.DoctorId, v.Assessment, v.Status.ToString(), v.CreatedAt, v.SignedAt))];
    }

    public async Task<IReadOnlyList<SignedVisitDto>> ListRecentSignedAsync(Guid patientId, int count, CancellationToken cancellationToken)
    {
        var rows = await db.VisitNotes
            .AsNoTracking()
            .Where(v => v.PatientId == patientId && v.Status == VisitStatus.Signed)
            .OrderByDescending(v => v.CreatedAt).ThenByDescending(v => v.Id)
            .Take(count)
            .Select(v => new { v.CreatedAt, v.Assessment, v.Plan })
            .ToListAsync(cancellationToken);

        return [.. rows.Select(v => new SignedVisitDto(DateOnly.FromDateTime(v.CreatedAt.UtcDateTime), v.Assessment, v.Plan))];
    }

    public async Task<IReadOnlyList<Guid>> ListSignedIdsAsync(Guid patientId, CancellationToken cancellationToken) =>
        await db.VisitNotes
            .AsNoTracking()
            .Where(v => v.PatientId == patientId && v.Status == VisitStatus.Signed)
            .OrderByDescending(v => v.CreatedAt).ThenByDescending(v => v.Id)
            .Select(v => v.Id)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<SignedVisitRefDto>> ListSignedAsync(int skip, int take, CancellationToken cancellationToken) =>
        await db.VisitNotes
            .AsNoTracking()
            .Where(v => v.Status == VisitStatus.Signed)
            .OrderByDescending(v => v.CreatedAt).ThenByDescending(v => v.Id)
            .Skip(skip)
            .Take(take)
            .Select(v => new SignedVisitRefDto(v.Id, v.PatientId))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<SignedVisitTextDto>> ListSignedTextAsync(
        Guid patientId, IReadOnlyCollection<Guid> visitIds, CancellationToken cancellationToken)
    {
        var rows = await db.VisitNotes
            .AsNoTracking()
            .Where(v => v.PatientId == patientId && v.Status == VisitStatus.Signed && visitIds.Contains(v.Id))
            .OrderByDescending(v => v.CreatedAt).ThenByDescending(v => v.Id)
            .Select(v => new { v.Id, v.CreatedAt, v.Subjective, v.Objective, v.Assessment, v.Plan })
            .ToListAsync(cancellationToken);

        return [.. rows.Select(v => new SignedVisitTextDto(
            v.Id, DateOnly.FromDateTime(v.CreatedAt.UtcDateTime), v.Subjective, v.Objective, v.Assessment, v.Plan))];
    }
}
