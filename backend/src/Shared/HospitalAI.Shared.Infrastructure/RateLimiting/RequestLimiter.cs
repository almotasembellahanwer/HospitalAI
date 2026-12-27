using HospitalAI.Shared.Infrastructure.Redis;
using StackExchange.Redis;

namespace HospitalAI.Shared.Infrastructure.RateLimiting;

public sealed record RequestLimit(int Requests, TimeSpan Period);

public sealed class RequestLimiter(IConnectionMultiplexer redis)
{
    private const string TakeScript =
        """
        local time = redis.call('TIME')
        local now = time[1] * 1000 + math.floor(time[2] / 1000)
        local limit = tonumber(ARGV[1])
        local period = tonumber(ARGV[2])
        local bucket = redis.call('HMGET', KEYS[1], 'left', 'at')
        local left = limit
        if bucket[1] then
          left = math.min(limit, tonumber(bucket[1]) + math.max(0, now - tonumber(bucket[2])) * limit / period)
        end
        if left < 1 then return math.ceil((1 - left) * period / limit) end
        redis.call('HSET', KEYS[1], 'left', tostring(left - 1), 'at', now)
        redis.call('PEXPIRE', KEYS[1], period)
        return 0
        """;

    public async Task<TimeSpan?> TakeAsync(string key, RequestLimit limit)
    {
        try
        {
            var wait = (long)await redis.GetDatabase().ScriptEvaluateAsync(
                TakeScript, [$"limit:{key}"], [limit.Requests, (long)limit.Period.TotalMilliseconds]);
            return wait == 0 ? null : TimeSpan.FromMilliseconds(wait);
        }
        catch (Exception exception) when (RedisFailure.Is(exception))
        {
            return null;
        }
    }
}
