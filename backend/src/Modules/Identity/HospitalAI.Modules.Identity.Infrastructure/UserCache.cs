using System.Text.Json;
using HospitalAI.Modules.Identity.Application;
using HospitalAI.Modules.Identity.Contracts;
using HospitalAI.Shared.Infrastructure.Redis;
using StackExchange.Redis;

namespace HospitalAI.Modules.Identity.Infrastructure;

internal sealed class UserCache(IConnectionMultiplexer redis)
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan BlockAfterChange = TimeSpan.FromSeconds(5);

    public async Task<CurrentUserDto?> FindAsync(Guid id)
    {
        try
        {
            var stored = await redis.GetDatabase().StringGetAsync(Key(id));
            return stored.IsNullOrEmpty ? null : JsonSerializer.Deserialize<CurrentUserDto>((string)stored!);
        }
        catch (Exception exception) when (RedisFailure.Is(exception) || exception is JsonException)
        {
            return null;
        }
    }

    public Task AddUnlessJustChangedAsync(CurrentUserDto user) =>
        TryAsync(db => db.StringSetAsync(Key(user.Id), JsonSerializer.Serialize(user), Lifetime, When.NotExists));

    public Task ForgetAsync(Guid id) =>
        TryAsync(db => db.StringSetAsync(Key(id), string.Empty, BlockAfterChange));

    private static RedisKey Key(Guid id) => $"user:{id}";

    private async Task TryAsync(Func<IDatabase, Task> write)
    {
        try
        {
            await write(redis.GetDatabase());
        }
        catch (Exception exception) when (RedisFailure.Is(exception))
        {
            return;
        }
    }
}

internal sealed class CachedUsers(UserReadModel database, UserCache cache) : IUserReadModel
{
    public async Task<CurrentUserDto?> FindActiveByIdAsync(Guid id, CancellationToken cancellationToken)
    {
        if (await cache.FindAsync(id) is { } cached)
        {
            return cached;
        }

        var user = await database.FindActiveByIdAsync(id, cancellationToken);
        if (user is not null)
        {
            await cache.AddUnlessJustChangedAsync(user);
        }

        return user;
    }
}
