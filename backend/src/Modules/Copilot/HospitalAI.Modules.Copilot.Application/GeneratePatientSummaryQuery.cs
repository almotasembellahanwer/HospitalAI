using HospitalAI.Modules.Clinical.Contracts;
using HospitalAI.Modules.Copilot.Domain;
using HospitalAI.Modules.Patients.Contracts;
using HospitalAI.Shared.Kernel;

namespace HospitalAI.Modules.Copilot.Application;

public sealed record GeneratePatientSummaryQuery(Guid PatientId, Guid UserId) : IQuery<PatientSummaryDto>;

/// <param name="Summary">Null when the patient has no signed visits.</param>
public sealed record PatientSummaryDto(string? Summary, int VisitsUsed, string? Model);

internal sealed class GeneratePatientSummaryQueryHandler(
    IPatientsModule patients, IClinicalModule clinical, IAiClient ai, AiCallRunner runner)
    : IQueryHandler<GeneratePatientSummaryQuery, PatientSummaryDto>
{
    private const int MaxVisits = 20;

    public async Task<Result<PatientSummaryDto>> Handle(GeneratePatientSummaryQuery query, CancellationToken cancellationToken)
    {
        var visits = await clinical.GetRecentSignedVisitsAsync(query.PatientId, MaxVisits, cancellationToken);
        if (visits.Count == 0)
        {
            var patient = await patients.GetClinicalContextAsync(query.PatientId, cancellationToken);
            return patient.IsSuccess ? new PatientSummaryDto(null, 0, null) : patient.Error!;
        }

        var call = await runner.RunAsync(
            AiOperation.Summary,
            query.UserId,
            query.PatientId,
            (context, token) => ai.SummarizeAsync(
                new AiSummaryRequest(
                    context.Provider,
                    context.Model,
                    context.Language,
                    context.Patient,
                    [.. visits.Select(v => new AiVisit(v.Date, v.Assessment, v.Plan))]),
                token),
            cancellationToken);
        if (!call.IsSuccess)
        {
            return call.Error!;
        }

        var (summary, model) = call.Value;
        return new PatientSummaryDto(summary.Summary, summary.VisitsUsed, model);
    }
}
