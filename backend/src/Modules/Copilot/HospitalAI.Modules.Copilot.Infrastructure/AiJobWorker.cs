using HospitalAI.Modules.Copilot.Application;
using HospitalAI.Modules.Copilot.Contracts;
using HospitalAI.Shared.Infrastructure.Redis;
using HospitalAI.Shared.Kernel;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace HospitalAI.Modules.Copilot.Infrastructure;

internal sealed partial class AiJobWorker(
    IServiceScopeFactory scopes, IAiJobStore jobs, AiJobOptions options, ILogger<AiJobWorker> logger) : BackgroundService
{
    private static readonly TimeSpan RedisRetryDelay = TimeSpan.FromSeconds(5);

    protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
        Task.WhenAll(Enumerable.Range(0, options.MaxParallel).Select(_ => LoopAsync(stoppingToken)));

    private async Task LoopAsync(CancellationToken stoppingToken)
    {
        await Task.Yield();
        while (!stoppingToken.IsCancellationRequested)
        {
            var pause = TimeSpan.Zero;
            try
            {
                if (await jobs.ClaimAsync() is { } lease)
                {
                    await ProcessAsync(lease, stoppingToken);
                }
                else
                {
                    pause = options.PollInterval;
                }
            }
            catch (Exception exception) when (RedisFailure.Is(exception))
            {
                LogRedisFailure(exception.GetType().Name);
                pause = RedisRetryDelay;
            }

            await Task.Delay(pause, stoppingToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }

    private async Task ProcessAsync(AiJobLease lease, CancellationToken stoppingToken)
    {
        using var telemetry = new AiJobTelemetry(lease);
        using var working = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
        using var finished = new CancellationTokenSource();
        var renewal = KeepLeaseAsync(lease, working, finished.Token);
        try
        {
            var result = await RunAsync(lease, working.Token);
            telemetry.Outcome = (result.IsSuccess ? AiJobStatus.Completed : AiJobStatus.Failed).ToString();
            _ = result.IsSuccess
                ? await jobs.CompleteAsync(lease, result.Value)
                : await jobs.FailAsync(lease, result.Error!.Code);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            await jobs.ReleaseAsync(lease);
        }
        catch (OperationCanceledException) when (working.IsCancellationRequested)
        {
            LogLeaseLost(lease.JobId);
        }
        finally
        {
            await finished.CancelAsync();
            await renewal;
        }
    }

    private async Task<Result<string>> RunAsync(AiJobLease lease, CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            return await scope.ServiceProvider.GetRequiredService<AiJobProcessor>().RunAsync(lease.Request, cancellationToken);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            LogJobCrashed(lease.JobId, exception.GetType().Name);
            return Error.Unavailable(AiErrorCodes.Unavailable, "The AI job failed.");
        }
    }

    private async Task KeepLeaseAsync(AiJobLease lease, CancellationTokenSource working, CancellationToken finished)
    {
        while (true)
        {
            await Task.Delay(options.Lease / 3, finished).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            if (finished.IsCancellationRequested)
            {
                return;
            }

            try
            {
                if (!await jobs.RenewAsync(lease))
                {
                    await working.CancelAsync();
                    return;
                }
            }
            catch (Exception exception) when (RedisFailure.Is(exception))
            {
                LogRedisFailure(exception.GetType().Name);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The AI job queue is unreachable: {Reason}")]
    private partial void LogRedisFailure(string reason);

    [LoggerMessage(Level = LogLevel.Warning, Message = "AI job {JobId} was taken over by another worker")]
    private partial void LogLeaseLost(Guid jobId);

    [LoggerMessage(Level = LogLevel.Error, Message = "AI job {JobId} failed unexpectedly: {Reason}")]
    private partial void LogJobCrashed(Guid jobId, string reason);
}
