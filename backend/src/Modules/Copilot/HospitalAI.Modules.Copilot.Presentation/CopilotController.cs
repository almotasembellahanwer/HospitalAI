using System.Runtime.CompilerServices;
using HospitalAI.Modules.Copilot.Application;
using HospitalAI.Modules.Identity.Contracts;
using HospitalAI.Shared.Infrastructure.Http;
using HospitalAI.Shared.Infrastructure.RateLimiting;
using HospitalAI.Shared.Kernel;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Hosting;

namespace HospitalAI.Modules.Copilot.Presentation;

public sealed record AiJobAccepted(Guid JobId);

public sealed class AskPatientQuestionRequest
{
    public string? Question { get; init; }
}

[ApiController]
[Route("api")]
[Authorize(Policy = IdentityPolicies.Doctor)]
public sealed class CopilotController : ControllerBase
{
    private const string IdempotencyHeader = "Idempotency-Key";
    private static readonly TimeSpan CheckInterval = TimeSpan.FromMilliseconds(500);
    private static readonly TimeSpan KeepAliveInterval = TimeSpan.FromSeconds(15);

    [HttpPost("visits/{id:guid}/ai/soap-draft")]
    [EnableRateLimiting(RateLimitPolicies.Ai)]
    public async Task<IResult> DraftSoap(
        Guid id,
        [FromHeader(Name = IdempotencyHeader)] string? idempotencyKey,
        [FromServices] ICommandHandler<EnqueueSoapDraftCommand, Guid> enqueue,
        CancellationToken cancellationToken) =>
        Accepted(await enqueue.Handle(new EnqueueSoapDraftCommand(id, User.UserId(), idempotencyKey), cancellationToken));

    [HttpPost("patients/{id:guid}/ai/summary")]
    [EnableRateLimiting(RateLimitPolicies.Ai)]
    public async Task<IResult> Summarize(
        Guid id,
        [FromQuery] bool refresh,
        [FromHeader(Name = IdempotencyHeader)] string? idempotencyKey,
        [FromServices] ICommandHandler<EnqueuePatientSummaryCommand, Guid> enqueue,
        CancellationToken cancellationToken) =>
        Accepted(await enqueue.Handle(new EnqueuePatientSummaryCommand(id, User.UserId(), refresh, idempotencyKey), cancellationToken));

    [HttpPost("patients/{id:guid}/ai/questions")]
    [EnableRateLimiting(RateLimitPolicies.Ai)]
    public async Task<IResult> Ask(
        Guid id,
        AskPatientQuestionRequest request,
        [FromHeader(Name = IdempotencyHeader)] string? idempotencyKey,
        [FromServices] ICommandHandler<EnqueuePatientQuestionCommand, Guid> enqueue,
        CancellationToken cancellationToken) =>
        Accepted(await enqueue.Handle(
            new EnqueuePatientQuestionCommand(id, User.UserId(), request.Question?.Trim() ?? string.Empty, idempotencyKey),
            cancellationToken));

    [HttpGet("ai/jobs/{id:guid}")]
    public async Task<IResult> Job(
        Guid id,
        [FromServices] IQueryHandler<GetAiJobQuery, AiJobDto> getJob,
        CancellationToken cancellationToken) =>
        (await getJob.Handle(new GetAiJobQuery(id, User.UserId()), cancellationToken)).ToHttpResult();

    [HttpGet("ai/jobs/{id:guid}/events")]
    public async Task<IResult> JobEvents(
        Guid id,
        [FromServices] IQueryHandler<GetAiJobQuery, AiJobDto> getJob,
        [FromServices] IHostApplicationLifetime lifetime,
        CancellationToken cancellationToken)
    {
        var query = new GetAiJobQuery(id, User.UserId());
        var first = await getJob.Handle(query, cancellationToken);
        return first.IsSuccess
            ? TypedResults.ServerSentEvents(FollowAsync(query, first.Value, getJob, lifetime.ApplicationStopping, cancellationToken))
            : first.ToHttpResult();
    }

    private static async IAsyncEnumerable<AiJobDto> FollowAsync(
        GetAiJobQuery query,
        AiJobDto first,
        IQueryHandler<GetAiJobQuery, AiJobDto> getJob,
        CancellationToken stopping,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        using var ending = CancellationTokenSource.CreateLinkedTokenSource(stopping, cancellationToken);
        var sent = first;
        var sentAt = TimeProvider.System.GetTimestamp();
        yield return sent;

        while (!sent.IsFinished())
        {
            await Task.Delay(CheckInterval, ending.Token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            if (ending.IsCancellationRequested)
            {
                yield break;
            }

            var current = await getJob.Handle(query, CancellationToken.None);
            if (!current.IsSuccess)
            {
                yield break;
            }

            var changed = current.Value.Status != sent.Status || current.Value.Position != sent.Position;
            if (changed || TimeProvider.System.GetElapsedTime(sentAt) >= KeepAliveInterval)
            {
                sent = current.Value;
                sentAt = TimeProvider.System.GetTimestamp();
                yield return sent;
            }
        }
    }

    private static IResult Accepted(Result<Guid> result) =>
        result.IsSuccess
            ? TypedResults.Accepted($"/api/ai/jobs/{result.Value}", new AiJobAccepted(result.Value))
            : result.ToHttpResult();
}
