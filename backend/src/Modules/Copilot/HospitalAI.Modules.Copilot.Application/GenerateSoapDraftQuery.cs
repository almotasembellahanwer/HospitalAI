using HospitalAI.Modules.Clinical.Contracts;
using HospitalAI.Modules.Copilot.Domain;
using HospitalAI.Shared.Kernel;

namespace HospitalAI.Modules.Copilot.Application;

/// <summary>Drafts SOAP text from a visit's raw notes. The draft is returned, never saved.</summary>
public sealed record GenerateSoapDraftQuery(Guid VisitId, Guid UserId) : IQuery<SoapDraftDto>;

public sealed record SoapDraftDto(string Subjective, string Objective, string Assessment, string Plan, string Model);

internal sealed class GenerateSoapDraftQueryHandler(IClinicalModule clinical, IAiClient ai, AiCallRunner runner)
    : IQueryHandler<GenerateSoapDraftQuery, SoapDraftDto>
{
    public async Task<Result<SoapDraftDto>> Handle(GenerateSoapDraftQuery query, CancellationToken cancellationToken)
    {
        var source = await clinical.GetDraftSourceAsync(query.VisitId, query.UserId, cancellationToken);
        if (!source.IsSuccess)
        {
            return source.Error!;
        }

        if (string.IsNullOrWhiteSpace(source.Value.RawNotes))
        {
            return CopilotErrors.NoRawNotes;
        }

        var call = await runner.RunAsync(
            AiOperation.SoapDraft,
            query.UserId,
            source.Value.PatientId,
            (context, token) => ai.DraftSoapAsync(
                new AiSoapDraftRequest(
                    context.Provider, context.Model, context.Language, context.Patient, source.Value.RawNotes),
                token),
            cancellationToken);
        if (!call.IsSuccess)
        {
            return call.Error!;
        }

        var (draft, model) = call.Value;
        return new SoapDraftDto(draft.Subjective, draft.Objective, draft.Assessment, draft.Plan, model);
    }
}
