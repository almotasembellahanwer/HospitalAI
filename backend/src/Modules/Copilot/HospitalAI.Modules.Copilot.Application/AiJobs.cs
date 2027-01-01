using System.Text.Json;
using HospitalAI.Modules.Copilot.Domain;
using HospitalAI.Shared.Kernel;

namespace HospitalAI.Modules.Copilot.Application;

public enum AiJobStatus
{
    Queued,
    Running,
    Completed,
    Failed,
}

public sealed record AiJobRequest(Guid UserId, AiOperation Operation, Guid TargetId, bool Refresh = false, string? Question = null);

public sealed record AiJobLease(Guid JobId, AiJobRequest Request, int Attempt, string? TraceParent = null);

public sealed record AiJobState(
    Guid JobId, AiJobRequest Request, AiJobStatus Status, int? Position, string? ResultJson, string? ErrorCode);

public interface IAiJobStore
{
    Task<Result<Guid>> EnqueueAsync(AiJobRequest request, string? idempotencyKey);

    Task<Result<Guid>> AddCompletedAsync(AiJobRequest request, string? idempotencyKey, string resultJson);

    Task<Result<AiJobState>> GetAsync(Guid jobId);

    Task<AiJobLease?> ClaimAsync();

    Task<bool> HasUnfinishedAsync();

    Task<bool> RenewAsync(AiJobLease lease);

    Task<bool> CompleteAsync(AiJobLease lease, string resultJson);

    Task<bool> FailAsync(AiJobLease lease, string errorCode);

    Task<bool> ReleaseAsync(AiJobLease lease);
}

public sealed class AiJobProcessor(
    IQueryHandler<GenerateSoapDraftQuery, SoapDraftDto> draftSoap,
    IQueryHandler<GeneratePatientSummaryQuery, PatientSummaryDto> summarize,
    IQueryHandler<AnswerPatientQuestionQuery, PatientAnswerDto> answer)
{
    public async Task<Result<string>> RunAsync(AiJobRequest request, CancellationToken cancellationToken) =>
        request.Operation switch
        {
            AiOperation.SoapDraft => ToJson(await draftSoap.Handle(
                new GenerateSoapDraftQuery(request.TargetId, request.UserId), cancellationToken)),
            AiOperation.Summary => ToJson(await summarize.Handle(
                new GeneratePatientSummaryQuery(request.TargetId, request.UserId, request.Refresh), cancellationToken)),
            AiOperation.Question => ToJson(await answer.Handle(
                new AnswerPatientQuestionQuery(request.TargetId, request.UserId, request.Question!), cancellationToken)),
            _ => throw new InvalidOperationException($"Unknown AI operation {request.Operation}."),
        };

    private static Result<string> ToJson<T>(Result<T> result) =>
        result.IsSuccess ? AiJobResult.ToJson(result.Value) : result.Error!;
}

internal static class AiJobResult
{
    public static string ToJson<T>(T value) => JsonSerializer.Serialize(value, JsonSerializerOptions.Web);
}
