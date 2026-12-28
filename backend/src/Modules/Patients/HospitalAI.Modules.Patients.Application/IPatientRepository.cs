using HospitalAI.Modules.Patients.Domain;
using HospitalAI.Shared.Kernel;

namespace HospitalAI.Modules.Patients.Application;

public interface IPatientRepository
{
    Task<long> NextMrnNumberAsync(CancellationToken cancellationToken);

    Task<Patient?> FindAsync(Guid id, CancellationToken cancellationToken);

    void Add(Patient patient);

    Task<Result> SaveChangesAsync(CancellationToken cancellationToken);
}
