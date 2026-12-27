using System.Text.Json;
using FluentValidation;
using HospitalAI.Modules.Clinical.Contracts;
using HospitalAI.Modules.Copilot.Domain;
using HospitalAI.Shared.Kernel;

namespace HospitalAI.Modules.Copilot.Application;

public sealed record EnqueueSoapDraftCommand(Guid VisitId, Guid UserId, string? IdempotencyKey) : ICommand<Guid>;

internal sealed class EnqueueSoapDraftCommandValidator : AbstractValidator<EnqueueSoapDraftCommand>
{
    public EnqueueSoapDraftCommandValidator() => RuleFor(c => c.IdempotencyKey).MaximumLength(AiJobLimits.IdempotencyKeyMaxLength);
}

internal sealed class EnqueueSoapDraftCommandHandler(IClinicalModule clinical, IAiJobStore jobs)
    : ICommandHandler<EnqueueSoapDraftCommand, Guid>
{
    public async Task<Result<Guid>> Handle(EnqueueSoapDraftCommand command, CancellationToken cancellationToken)
    {
        var source = await clinical.GetDraftSourceAsync(command.VisitId, command.UserId, cancellationToken);
        if (!source.IsSuccess)
        {
            return source.Error!;
        }

        return string.IsNullOrWhiteSpace(source.Value.RawNotes)
            ? CopilotErrors.NoRawNotes
            : await jobs.EnqueueAsync(
                new AiJobRequest(command.UserId, AiOperation.SoapDraft, command.VisitId), command.IdempotencyKey);
    }
}

public sealed record EnqueuePatientSummaryCommand(Guid PatientId, Guid UserId, bool Refresh, string? IdempotencyKey) : ICommand<Guid>;

internal sealed class EnqueuePatientSummaryCommandValidator : AbstractValidator<EnqueuePatientSummaryCommand>
{
    public EnqueuePatientSummaryCommandValidator() => RuleFor(c => c.IdempotencyKey).MaximumLength(AiJobLimits.IdempotencyKeyMaxLength);
}

internal sealed class EnqueuePatientSummaryCommandHandler(PatientSummaries summaries, IAiJobStore jobs)
    : ICommandHandler<EnqueuePatientSummaryCommand, Guid>
{
    public async Task<Result<Guid>> Handle(EnqueuePatientSummaryCommand command, CancellationToken cancellationToken)
    {
        var source = await summaries.PrepareAsync(command.PatientId, command.UserId, cancellationToken);
        if (!source.IsSuccess)
        {
            return source.Error!;
        }

        var request = new AiJobRequest(command.UserId, AiOperation.Summary, command.PatientId, command.Refresh);
        return await summaries.FindReadyAsync(source.Value, command.Refresh) is { } ready
            ? await jobs.AddCompletedAsync(request, command.IdempotencyKey, AiJobResult.ToJson(ready))
            : await jobs.EnqueueAsync(request, command.IdempotencyKey);
    }
}

public sealed record GetAiJobQuery(Guid JobId, Guid UserId) : IQuery<AiJobDto>;

public sealed record AiJobDto(
    Guid Id, string Operation, string Status, int? Position, JsonElement? Result, string? ErrorCode)
{
    public bool IsFinished() => Status is nameof(AiJobStatus.Completed) or nameof(AiJobStatus.Failed);
}

internal sealed class GetAiJobQueryHandler(IAiJobStore jobs) : IQueryHandler<GetAiJobQuery, AiJobDto>
{
    public async Task<Result<AiJobDto>> Handle(GetAiJobQuery query, CancellationToken cancellationToken)
    {
        var found = await jobs.GetAsync(query.JobId);
        if (!found.IsSuccess)
        {
            return found.Error!;
        }

        var job = found.Value;
        if (job.Request.UserId != query.UserId)
        {
            return CopilotErrors.JobNotFound;
        }

        JsonElement? result = job.ResultJson is null ? null : JsonElement.Parse(job.ResultJson);
        return new AiJobDto(
            job.JobId, job.Request.Operation.ToString(), job.Status.ToString(), job.Position, result, job.ErrorCode);
    }
}

internal static class AiJobLimits
{
    public const int IdempotencyKeyMaxLength = 100;
}
