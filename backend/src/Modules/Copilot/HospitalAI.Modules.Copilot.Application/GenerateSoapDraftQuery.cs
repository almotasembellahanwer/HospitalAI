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

        var context = await runner.GetContextAsync(query.UserId, source.Value.PatientId, cancellationToken);
        if (!context.IsSuccess)
        {
            return context.Error!;
        }

        var (provider, model, language, patient) = context.Value;
        var call = await runner.RunAsync(
            AiOperation.SoapDraft,
            query.UserId,
            source.Value.PatientId,
            context.Value,
            token => ai.DraftSoapAsync(
                new AiSoapDraftRequest(provider, model, language, patient, source.Value.RawNotes), token),
            cancellationToken);
        if (!call.IsSuccess)
        {
            return call.Error!;
        }

        var draft = call.Value;
        return new SoapDraftDto(draft.Subjective, draft.Objective, draft.Assessment, draft.Plan, model);
    }
}
