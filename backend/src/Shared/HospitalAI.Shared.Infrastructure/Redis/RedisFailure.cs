using StackExchange.Redis;

namespace HospitalAI.Shared.Infrastructure.Redis;

public static class RedisFailure
{
    public static bool Is(Exception exception) => exception is RedisException or TimeoutException;
}
