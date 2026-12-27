using HospitalAI.Modules.Clinical.Domain;
using HospitalAI.Shared.Kernel;

namespace HospitalAI.Modules.Clinical.Application;

public interface IVisitRepository
{
    Task<VisitNote?> FindAsync(Guid id, CancellationToken cancellationToken);

    void Add(VisitNote visit);

    /// <summary>Returns <see cref="VisitErrors.Stale"/> when another save got there first.</summary>
    Task<Result> SaveChangesAsync(CancellationToken cancellationToken);
}
