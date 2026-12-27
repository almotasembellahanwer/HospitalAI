using HospitalAI.Modules.Clinical.Application;
using HospitalAI.Modules.Clinical.Domain;
using HospitalAI.Shared.Kernel;
using Microsoft.EntityFrameworkCore;

namespace HospitalAI.Modules.Clinical.Infrastructure;

internal sealed class VisitRepository(ClinicalDbContext db) : IVisitRepository
{
    public Task<VisitNote?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        db.VisitNotes.FirstOrDefaultAsync(v => v.Id == id, cancellationToken);

    public void Add(VisitNote visit) => db.VisitNotes.Add(visit);

    public async Task<Result> SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return Result.Success();
        }
        catch (DbUpdateConcurrencyException)
        {
            return VisitErrors.Stale;
        }
    }
}
