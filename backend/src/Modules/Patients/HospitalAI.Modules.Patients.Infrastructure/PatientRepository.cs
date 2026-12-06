using HospitalAI.Modules.Patients.Application;
using HospitalAI.Modules.Patients.Domain;
using Microsoft.EntityFrameworkCore;

namespace HospitalAI.Modules.Patients.Infrastructure;

internal sealed class PatientRepository(PatientsDbContext db) : IPatientRepository
{
    public async Task<long> NextMrnNumberAsync(CancellationToken cancellationToken) =>
        await db.Database
            .SqlQueryRaw<long>($"SELECT nextval('{PatientsDbContext.Schema}.{PatientsDbContext.MrnSequence}') AS \"Value\"")
            .SingleAsync(cancellationToken);

    public void Add(Patient patient) => db.Patients.Add(patient);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}
