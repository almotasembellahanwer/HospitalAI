using HospitalAI.Modules.Copilot.Domain;
using HospitalAI.Shared.Kernel;

namespace HospitalAI.Modules.Copilot.Application;

public sealed record GeneratePatientSummaryQuery(Guid PatientId, Guid UserId, bool Refresh) : IQuery<PatientSummaryDto>;

/// <param name="Summary">Null when the patient has no signed visits.</param>
public sealed record PatientSummaryDto(string? Summary, int VisitsUsed, string? Model);

internal sealed class GeneratePatientSummaryQueryHandler(PatientSummaries summaries, IAiClient ai, AiCallRunner runner)
    : IQueryHandler<GeneratePatientSummaryQuery, PatientSummaryDto>
{
    public async Task<Result<PatientSummaryDto>> Handle(GeneratePatientSummaryQuery query, CancellationToken cancellationToken)
    {
        var source = await summaries.PrepareAsync(query.PatientId, query.UserId, cancellationToken);
        if (!source.IsSuccess)
        {
            return source.Error!;
        }

        if (await summaries.FindReadyAsync(source.Value, query.Refresh) is { } ready)
        {
            return ready;
        }

        var call = await runner.RunAsync(
            AiOperation.Summary,
            query.UserId,
            query.PatientId,
            source.Value.Context,
            token => ai.SummarizeAsync(source.Value.Request, token),
            cancellationToken);
        if (!call.IsSuccess)
        {
            return call.Error!;
        }

        var summary = new PatientSummaryDto(call.Value.Summary, call.Value.VisitsUsed, source.Value.Context.Model);
        await summaries.StoreAsync(source.Value, summary);
        return summary;
    }
}
