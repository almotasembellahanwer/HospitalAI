using HospitalAI.Modules.Patients.Domain;

namespace HospitalAI.Modules.Patients.Application;

public interface IPatientRepository
{
    Task<long> NextMrnNumberAsync(CancellationToken cancellationToken);

    void Add(Patient patient);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
