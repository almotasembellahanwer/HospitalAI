using HospitalAI.Modules.Clinical.Domain;
using HospitalAI.Shared.Kernel;

namespace HospitalAI.Modules.Clinical.Application;

internal static class VisitRepositoryExtensions
{
    /// <summary>
    /// Loads a note the doctor may change. The signed check comes before the version check, because
    /// "already signed" tells the doctor more than "reload and try again".
    /// </summary>
    public static async Task<Result<VisitNote>> FindEditableAsync(
        this IVisitRepository visits, Guid visitId, Guid doctorId, uint version, CancellationToken cancellationToken)
    {
        var visit = await visits.FindAsync(visitId, cancellationToken);
        if (visit is null)
        {
            return VisitErrors.NotFound;
        }

        if (visit.DoctorId != doctorId)
        {
            return VisitErrors.NotOwner;
        }

        if (visit.Status == VisitStatus.Signed)
        {
            return VisitErrors.AlreadySigned;
        }

        return visit.Version == version ? visit : VisitErrors.Stale;
    }
}
