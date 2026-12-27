using HospitalAI.Modules.Clinical.Contracts;
using HospitalAI.Shared.Kernel;

namespace HospitalAI.Modules.Copilot.Application;

public interface IAiSummaryCache
{
    Task<PatientSummaryDto?> FindAsync(Guid patientId, AiSummaryRequest request);

    Task StoreAsync(Guid patientId, AiSummaryRequest request, PatientSummaryDto summary);
}

public sealed record PatientSummarySource(Guid PatientId, AiCallContext Context, AiSummaryRequest Request);

public sealed class PatientSummaries(AiCallRunner runner, IClinicalModule clinical, IAiSummaryCache cache)
{
    private const int MaxVisits = 20;

    public async Task<Result<PatientSummarySource>> PrepareAsync(
        Guid patientId, Guid userId, CancellationToken cancellationToken)
    {
        var context = await runner.GetContextAsync(userId, patientId, cancellationToken);
        if (!context.IsSuccess)
        {
            return context.Error!;
        }

        var visits = await clinical.GetRecentSignedVisitsAsync(patientId, MaxVisits, cancellationToken);
        return new PatientSummarySource(
            patientId,
            context.Value,
            new AiSummaryRequest(
                context.Value.Provider,
                context.Value.Model,
                context.Value.Language,
                context.Value.Patient,
                [.. visits.Select(v => new AiVisit(v.Date, v.Assessment, v.Plan))]));
    }

    public async Task<PatientSummaryDto?> FindReadyAsync(PatientSummarySource source, bool refresh)
    {
        if (source.Request.Visits.Count == 0)
        {
            return new PatientSummaryDto(null, 0, null);
        }

        return refresh ? null : await cache.FindAsync(source.PatientId, source.Request);
    }

    public Task StoreAsync(PatientSummarySource source, PatientSummaryDto summary) =>
        cache.StoreAsync(source.PatientId, source.Request, summary);
}
