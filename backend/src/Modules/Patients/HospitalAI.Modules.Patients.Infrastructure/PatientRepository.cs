using HospitalAI.Modules.Patients.Application;
using HospitalAI.Modules.Patients.Domain;
using HospitalAI.Shared.Kernel;
using Microsoft.EntityFrameworkCore;

namespace HospitalAI.Modules.Patients.Infrastructure;

internal sealed class PatientRepository(PatientsDbContext db) : IPatientRepository
{
    public async Task<long> NextMrnNumberAsync(CancellationToken cancellationToken) =>
        await db.Database
            .SqlQueryRaw<long>($"SELECT nextval('{PatientsDbContext.Schema}.{PatientsDbContext.MrnSequence}') AS \"Value\"")
            .SingleAsync(cancellationToken);

    public Task<Patient?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        db.Patients.FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

    public void Add(Patient patient) => db.Patients.Add(patient);

    public async Task<Result> SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return Result.Success();
        }
        catch (DbUpdateConcurrencyException)
        {
            return PatientErrors.Stale;
        }
    }
}
