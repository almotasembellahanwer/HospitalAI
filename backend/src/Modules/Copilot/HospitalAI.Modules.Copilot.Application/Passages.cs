namespace HospitalAI.Modules.Copilot.Application;

public enum VisitSection
{
    Subjective,
    Objective,
    Assessment,
    Plan,
}

public sealed record PassageLocation(Guid VisitId, VisitSection Section, int Start, int Length);

public sealed record EmbeddedPassage(VisitSection Section, int Start, int Length, float[] Vector);

public interface IPassageIndex
{
    const int ClosestCount = 8;

    Task<IReadOnlySet<Guid>> GetIndexedVisitIdsAsync(
        IReadOnlyCollection<Guid> visitIds, string model, CancellationToken cancellationToken);

    Task SaveVisitAsync(
        Guid patientId, Guid visitId, string model, IReadOnlyList<EmbeddedPassage> passages, CancellationToken cancellationToken);

    Task<IReadOnlyList<PassageLocation>> FindClosestAsync(
        Guid patientId, string model, float[] vector, CancellationToken cancellationToken);
}
