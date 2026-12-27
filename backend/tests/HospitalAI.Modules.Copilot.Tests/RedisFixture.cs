using HospitalAI.Modules.Copilot.Infrastructure;
using StackExchange.Redis;
using Testcontainers.Redis;

namespace HospitalAI.Modules.Copilot.Tests;

public sealed class RedisFixture : IAsyncLifetime
{
    private readonly RedisContainer _container = new RedisBuilder("redis:8-alpine").Build();

    public string ConnectionString => _container.GetConnectionString();
    public IConnectionMultiplexer Connection { get; private set; } = null!;

    public async ValueTask InitializeAsync()
    {
        await _container.StartAsync();
        Connection = await ConnectionMultiplexer.ConnectAsync(ConnectionString);
    }

    public async ValueTask DisposeAsync()
    {
        await Connection.DisposeAsync();
        await _container.DisposeAsync();
    }

    public static AiJobOptions NewOptions() => new() { KeyPrefix = Guid.NewGuid().ToString("N") };
}
