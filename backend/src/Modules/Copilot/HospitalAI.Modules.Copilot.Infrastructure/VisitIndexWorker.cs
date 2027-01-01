using System.Diagnostics;
using HospitalAI.Modules.Clinical.Contracts;
using HospitalAI.Modules.Copilot.Application;
using HospitalAI.Shared.Infrastructure.Redis;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace HospitalAI.Modules.Copilot.Infrastructure;

internal sealed partial class VisitIndexWorker(
    IServiceScopeFactory scopes,
    IAiJobStore jobs,
    RedisVisitIndexLock indexLock,
    VisitIndexOptions options,
    EmbeddingSettings embedding,
    ILogger<VisitIndexWorker> logger) : BackgroundService
{
    private const string CircuitOpen = "circuit_open";

    private readonly VisitRetryWaits _waits = new(TimeProvider.System);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Yield();
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await PassAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (OperationCanceledException)
            {
                LogLockLost();
            }
            catch (Exception exception)
            {
                LogPassFailed(exception.GetType().Name);
            }

            await Task.Delay(options.Interval, stoppingToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }

    private async Task PassAsync(CancellationToken stoppingToken)
    {
        var owner = Guid.NewGuid().ToString("N");
        if (await jobs.HasUnfinishedAsync() || !await indexLock.TryAcquireAsync(owner))
        {
            return;
        }

        using var working = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
        using var finished = new CancellationTokenSource();
        var renewal = KeepLockAsync(owner, working, finished.Token);
        try
        {
            await IndexPendingAsync(owner, working);
        }
        finally
        {
            await finished.CancelAsync();
            await renewal;
            await ReleaseAsync(owner);
        }
    }

    private async Task IndexPendingAsync(string owner, CancellationTokenSource working)
    {
        var cancellationToken = working.Token;
        var skip = 0;
        while (true)
        {
            IReadOnlyList<SignedVisitRefDto> page;
            IReadOnlySet<Guid> indexed;
            await using (var scope = scopes.CreateAsyncScope())
            {
                page = await scope.ServiceProvider.GetRequiredService<IClinicalModule>()
                    .ListSignedVisitsAsync(skip, options.PageSize, cancellationToken);
                if (page.Count == 0)
                {
                    return;
                }

                indexed = await scope.ServiceProvider.GetRequiredService<IPassageIndex>()
                    .GetIndexedVisitIdsAsync([.. page.Select(v => v.VisitId)], embedding.Model, cancellationToken);
            }

            foreach (var visit in page.Where(v => !indexed.Contains(v.VisitId) && !_waits.IsWaiting(v.VisitId)))
            {
                if (await jobs.HasUnfinishedAsync() || !await IndexVisitAsync(visit, owner, working))
                {
                    return;
                }
            }

            skip += page.Count;
        }
    }

    private async Task<bool> IndexVisitAsync(SignedVisitRefDto visit, string owner, CancellationTokenSource working)
    {
        var cancellationToken = working.Token;

        async Task ConfirmLockAsync()
        {
            if (!await indexLock.RenewAsync(owner))
            {
                await working.CancelAsync();
            }

            cancellationToken.ThrowIfCancellationRequested();
        }

        var started = Stopwatch.GetTimestamp();
        string? error;
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var result = await scope.ServiceProvider.GetRequiredService<VisitIndexer>()
                .IndexAsync(visit.PatientId, visit.VisitId, ConfirmLockAsync, cancellationToken);
            error = result.Error?.Code;
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested && !RedisFailure.Is(exception))
        {
            error = exception.GetType().Name;
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (error == CircuitOpen)
        {
            return false;
        }

        VisitIndexTelemetry.Record(Stopwatch.GetElapsedTime(started), error is not null);
        if (error is null)
        {
            _waits.Succeeded(visit.VisitId);
        }
        else
        {
            _waits.Failed(visit.VisitId);
            LogVisitFailed(visit.VisitId, error);
        }

        return true;
    }

    private async Task KeepLockAsync(string owner, CancellationTokenSource working, CancellationToken finished)
    {
        while (true)
        {
            await Task.Delay(options.LockDuration / 3, finished).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            if (finished.IsCancellationRequested)
            {
                return;
            }

            try
            {
                if (!await indexLock.RenewAsync(owner))
                {
                    await working.CancelAsync();
                    return;
                }
            }
            catch (Exception exception) when (RedisFailure.Is(exception))
            {
                LogPassFailed(exception.GetType().Name);
            }
        }
    }

    private async Task ReleaseAsync(string owner)
    {
        try
        {
            await indexLock.ReleaseAsync(owner);
        }
        catch (Exception exception) when (RedisFailure.Is(exception))
        {
            LogPassFailed(exception.GetType().Name);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Visit indexing stopped its pass: {Reason}")]
    private partial void LogPassFailed(string reason);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Visit indexing lost its lock to another copy")]
    private partial void LogLockLost();

    [LoggerMessage(Level = LogLevel.Warning, Message = "Visit {VisitId} could not be indexed: {Code}")]
    private partial void LogVisitFailed(Guid visitId, string code);
}
