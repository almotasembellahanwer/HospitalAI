using StackExchange.Redis;

namespace HospitalAI.Modules.Copilot.Infrastructure;

internal sealed class RedisVisitIndexLock(IConnectionMultiplexer redis, VisitIndexOptions options)
{
    private const string IfOwned = "if redis.call('GET', KEYS[1]) ~= ARGV[1] then return 0 end\n";
    private const string RenewScript = IfOwned + "return redis.call('PEXPIRE', KEYS[1], ARGV[2])";
    private const string ReleaseScript = IfOwned + "return redis.call('DEL', KEYS[1])";

    private readonly RedisKey _key = $"{{{options.KeyPrefix}}}:lock";

    public Task<bool> TryAcquireAsync(string owner) =>
        redis.GetDatabase().StringSetAsync(_key, owner, options.LockDuration, When.NotExists);

    public async Task<bool> RenewAsync(string owner) =>
        (int)await redis.GetDatabase().ScriptEvaluateAsync(
            RenewScript, [_key], [owner, (long)options.LockDuration.TotalMilliseconds]) == 1;

    public Task ReleaseAsync(string owner) =>
        redis.GetDatabase().ScriptEvaluateAsync(ReleaseScript, [_key], [owner]);
}
