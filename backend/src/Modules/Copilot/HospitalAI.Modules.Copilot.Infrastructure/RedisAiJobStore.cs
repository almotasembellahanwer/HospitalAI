using System.Diagnostics;
using System.Globalization;
using HospitalAI.Modules.Copilot.Application;
using HospitalAI.Modules.Copilot.Contracts;
using HospitalAI.Modules.Copilot.Domain;
using HospitalAI.Shared.Infrastructure.Redis;
using HospitalAI.Shared.Kernel;
using StackExchange.Redis;

namespace HospitalAI.Modules.Copilot.Infrastructure;

public sealed class RedisAiJobStore(IConnectionMultiplexer redis, AiJobOptions options) : IAiJobStore
{
    private const string EnqueueScript =
        """
        if KEYS[4] then
          local existing = redis.call('GET', KEYS[4])
          if existing and redis.call('EXISTS', ARGV[1] .. existing) == 1 then return existing end
        end
        if not ARGV[11] then
          local unfinished = 0
          for _, key in ipairs({ KEYS[2], KEYS[3] }) do
            for _, id in ipairs(redis.call('ZRANGE', key, 0, -1)) do
              if redis.call('HGET', ARGV[1] .. id, 'user') == ARGV[3] then unfinished = unfinished + 1 end
            end
          end
          if unfinished >= tonumber(ARGV[8]) then return '' end
        end
        local seq = redis.call('INCR', KEYS[1])
        local job = ARGV[1] .. ARGV[2]
        redis.call('HSET', job, 'user', ARGV[3], 'operation', ARGV[4], 'target', ARGV[5],
          'refresh', ARGV[7], 'status', 'Queued', 'attempts', 0, 'seq', seq, 'trace', ARGV[9])
        redis.call('EXPIRE', job, ARGV[6])
        if ARGV[10] ~= '' then redis.call('HSET', job, 'question', ARGV[10]) end
        if ARGV[11] then
          redis.call('HSET', job, 'status', 'Completed', 'result', ARGV[11])
        else
          redis.call('ZADD', KEYS[2], seq, ARGV[2])
        end
        if KEYS[4] then redis.call('SET', KEYS[4], ARGV[2], 'EX', ARGV[6]) end
        return ARGV[2]
        """;

    private const string ClaimScript =
        """
        local time = redis.call('TIME')
        local now = time[1] * 1000 + math.floor(time[2] / 1000)
        for _, id in ipairs(redis.call('ZRANGEBYSCORE', KEYS[2], '-inf', now)) do
          redis.call('ZREM', KEYS[2], id)
          local job = ARGV[1] .. id
          if redis.call('EXISTS', job) == 1 then
            if tonumber(redis.call('HGET', job, 'attempts')) >= tonumber(ARGV[4]) then
              redis.call('HSET', job, 'status', 'Failed', 'error', ARGV[5])
              redis.call('EXPIRE', job, ARGV[7])
            else
              redis.call('HSET', job, 'status', 'Queued')
              redis.call('ZADD', KEYS[1], redis.call('HGET', job, 'seq'), id)
            end
          end
        end
        if redis.call('ZCARD', KEYS[2]) >= tonumber(ARGV[3]) then return nil end
        while true do
          local next = redis.call('ZPOPMIN', KEYS[1])
          local id = next[1]
          if not id then return nil end
          local job = ARGV[1] .. id
          if redis.call('EXISTS', job) == 1 then
            local attempt = redis.call('HINCRBY', job, 'attempts', 1)
            redis.call('HSET', job, 'status', 'Running')
            redis.call('EXPIRE', job, ARGV[6])
            redis.call('ZADD', KEYS[2], now + ARGV[2], id)
            local data = redis.call('HMGET', job, 'user', 'operation', 'target', 'refresh', 'trace', 'question')
            return { id, data[1], data[2], data[3], data[4], tostring(attempt), data[5] or '', data[6] or '' }
          end
        end
        """;

    private const string OwnsLease =
        """
        local held = redis.call('HMGET', KEYS[1], 'status', 'attempts')
        if held[1] ~= 'Running' or held[2] ~= ARGV[2] then return 0 end

        """;

    private const string RenewScript = OwnsLease +
        """
        local time = redis.call('TIME')
        local now = time[1] * 1000 + math.floor(time[2] / 1000)
        redis.call('ZADD', KEYS[2], now + ARGV[3], ARGV[1])
        redis.call('EXPIRE', KEYS[1], ARGV[4])
        return 1
        """;

    private const string FinishScript = OwnsLease +
        """
        redis.call('HSET', KEYS[1], 'status', ARGV[3], ARGV[4], ARGV[5])
        redis.call('EXPIRE', KEYS[1], ARGV[6])
        redis.call('ZREM', KEYS[2], ARGV[1])
        return 1
        """;

    private const string ReleaseScript = OwnsLease +
        """
        redis.call('HSET', KEYS[1], 'status', 'Queued')
        redis.call('HINCRBY', KEYS[1], 'attempts', -1)
        redis.call('ZREM', KEYS[2], ARGV[1])
        redis.call('ZADD', KEYS[3], redis.call('HGET', KEYS[1], 'seq'), ARGV[1])
        return 1
        """;

    private readonly string _root = $"{{{options.KeyPrefix}}}:";

    private IDatabase Db => redis.GetDatabase();
    private string JobPrefix => $"{_root}job:";
    private RedisKey Sequence => $"{_root}seq";
    private RedisKey Queued => $"{_root}queued";
    private RedisKey Running => $"{_root}running";

    public Task<Result<Guid>> EnqueueAsync(AiJobRequest request, string? idempotencyKey) =>
        AddAsync(request, idempotencyKey, options.PendingTtl, []);

    public Task<Result<Guid>> AddCompletedAsync(AiJobRequest request, string? idempotencyKey, string resultJson) =>
        AddAsync(request, idempotencyKey, options.ResultTtl, [resultJson]);

    private async Task<Result<Guid>> AddAsync(
        AiJobRequest request, string? idempotencyKey, TimeSpan lifetime, RedisValue[] result)
    {
        var jobId = Guid.CreateVersion7();
        RedisKey[] keys = string.IsNullOrWhiteSpace(idempotencyKey)
            ? [Sequence, Queued, Running]
            : [Sequence, Queued, Running, $"{_root}key:{request.UserId}:{idempotencyKey}"];

        try
        {
            var added = (string)(await Db.ScriptEvaluateAsync(
                EnqueueScript,
                keys,
                [
                    JobPrefix,
                    jobId.ToString(),
                    request.UserId.ToString(),
                    request.Operation.ToString(),
                    request.TargetId.ToString(),
                    Seconds(lifetime),
                    request.Refresh,
                    options.MaxUnfinishedPerUser,
                    Activity.Current?.Id ?? string.Empty,
                    request.Question ?? string.Empty,
                    .. result,
                ]))!;
            if (added.Length == 0)
            {
                return CopilotErrors.TooManyJobs;
            }

            var stored = Guid.Parse(added);
            if (stored == jobId)
            {
                return jobId;
            }

            var existing = await GetAsync(stored);
            return existing.IsSuccess && existing.Value.Request != request ? CopilotErrors.IdempotencyKeyReused : stored;
        }
        catch (Exception exception) when (RedisFailure.Is(exception))
        {
            return CopilotErrors.Unavailable;
        }
    }

    public async Task<Result<AiJobState>> GetAsync(Guid jobId)
    {
        try
        {
            var fields = (await Db.HashGetAllAsync(JobKey(jobId))).ToDictionary(f => (string)f.Name!, f => (string)f.Value!);
            if (fields.Count == 0)
            {
                return CopilotErrors.JobNotFound;
            }

            var status = Enum.Parse<AiJobStatus>(fields["status"]);
            var rank = status == AiJobStatus.Queued ? await Db.SortedSetRankAsync(Queued, jobId.ToString()) : null;
            return new AiJobState(
                jobId,
                ReadRequest(
                    fields["user"],
                    fields["operation"],
                    fields["target"],
                    fields["refresh"],
                    fields.GetValueOrDefault("question")),
                status,
                rank is null ? null : (int)rank.Value + 1,
                fields.GetValueOrDefault("result"),
                fields.GetValueOrDefault("error"));
        }
        catch (Exception exception) when (RedisFailure.Is(exception))
        {
            return CopilotErrors.Unavailable;
        }
    }

    public async Task<bool> HasUnfinishedAsync() =>
        await Db.SortedSetLengthAsync(Queued) + await Db.SortedSetLengthAsync(Running) > 0;

    public async Task<AiJobLease?> ClaimAsync()
    {
        var claimed = await Db.ScriptEvaluateAsync(
            ClaimScript,
            [Queued, Running],
            [
                JobPrefix,
                (long)options.Lease.TotalMilliseconds,
                options.MaxParallel,
                options.MaxAttempts,
                AiErrorCodes.Unavailable,
                Seconds(options.PendingTtl),
                Seconds(options.ResultTtl),
            ]);
        if (claimed.IsNull)
        {
            return null;
        }

        var values = (string[])claimed!;
        return new AiJobLease(
            Guid.Parse(values[0]),
            ReadRequest(values[1], values[2], values[3], values[4], values[7]),
            int.Parse(values[5], CultureInfo.InvariantCulture),
            values[6]);
    }

    public Task<bool> RenewAsync(AiJobLease lease) => ChangeAsync(
        RenewScript, lease, (long)options.Lease.TotalMilliseconds, Seconds(options.PendingTtl));

    public Task<bool> CompleteAsync(AiJobLease lease, string resultJson) => ChangeAsync(
        FinishScript, lease, nameof(AiJobStatus.Completed), "result", resultJson, Seconds(options.ResultTtl));

    public Task<bool> FailAsync(AiJobLease lease, string errorCode) => ChangeAsync(
        FinishScript, lease, nameof(AiJobStatus.Failed), "error", errorCode, Seconds(options.ResultTtl));

    public Task<bool> ReleaseAsync(AiJobLease lease) => ChangeAsync(ReleaseScript, lease);

    private async Task<bool> ChangeAsync(string script, AiJobLease lease, params RedisValue[] arguments) =>
        (int)await Db.ScriptEvaluateAsync(
            script,
            [JobKey(lease.JobId), Running, Queued],
            [lease.JobId.ToString(), lease.Attempt, .. arguments]) == 1;

    private static AiJobRequest ReadRequest(
        string user, string operation, string target, string refresh, string? question) =>
        new(
            Guid.Parse(user),
            Enum.Parse<AiOperation>(operation),
            Guid.Parse(target),
            refresh == "1",
            string.IsNullOrEmpty(question) ? null : question);

    private static long Seconds(TimeSpan duration) => (long)duration.TotalSeconds;

    private RedisKey JobKey(Guid jobId) => $"{JobPrefix}{jobId}";
}
