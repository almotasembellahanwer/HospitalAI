using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using StackExchange.Redis;
using Testcontainers.Redis;

namespace HospitalAI.Modules.Identity.Tests;

public sealed class UserCacheTests : IAsyncLifetime
{
    private const string Doctor = "doctor@hospital.local";
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;
    private readonly PostgresFixture _postgres = new();
    private readonly RedisContainer _redis = new RedisBuilder("redis:8-alpine").Build();
    private AuthHostFactory _first = null!;
    private AuthHostFactory _second = null!;

    public async ValueTask InitializeAsync()
    {
        await Task.WhenAll(_postgres.InitializeAsync().AsTask(), _redis.StartAsync());
        var database = await _postgres.CreateDatabaseAsync();
        _first = new AuthHostFactory(database, new MutableTimeProvider(), _redis.GetConnectionString());
        _second = new AuthHostFactory(database, new MutableTimeProvider(), _redis.GetConnectionString());
    }

    public async ValueTask DisposeAsync()
    {
        await _first.DisposeAsync();
        await _second.DisposeAsync();
        await _redis.DisposeAsync();
        await _postgres.DisposeAsync();
    }

    [Fact]
    public async Task A_user_is_read_from_the_cache_for_at_most_a_minute()
    {
        using var client = await LoginAsync(_first);
        var id = (await MeAsync(client)).GetProperty("id").GetGuid();
        await RenameInDatabaseAsync("Changed Directly");

        Assert.NotEqual("Changed Directly", (await MeAsync(client)).GetProperty("fullName").GetString());

        await using var redis = await ConnectionMultiplexer.ConnectAsync(_redis.GetConnectionString());
        var lifetime = await redis.GetDatabase().KeyTimeToLiveAsync($"user:{id}");
        Assert.InRange(lifetime!.Value, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(60));
    }

    [Fact]
    public async Task A_change_is_seen_at_once_by_every_instance()
    {
        using var first = await LoginAsync(_first);
        using var second = await LoginAsync(_second);
        Assert.Equal("en", (await MeAsync(second)).GetProperty("preferredLanguage").GetString());

        foreach (var language in new[] { "ar", "en", "ar" })
        {
            var changed = await first.PutAsJsonAsync(new Uri("/api/auth/me/language", UriKind.Relative), new { language }, Ct);
            Assert.Equal(HttpStatusCode.NoContent, changed.StatusCode);
            Assert.Equal(language, (await MeAsync(second)).GetProperty("preferredLanguage").GetString());
        }
    }

    [Fact]
    public async Task Nothing_is_cached_right_after_a_change_so_a_slow_reader_cannot_restore_old_data()
    {
        using var client = await LoginAsync(_first);
        await client.PutAsJsonAsync(new Uri("/api/auth/me/language", UriKind.Relative), new { language = "ar" }, Ct);
        await MeAsync(client);
        await RenameInDatabaseAsync("Changed Directly");

        Assert.Equal("Changed Directly", (await MeAsync(client)).GetProperty("fullName").GetString());
    }

    private async Task RenameInDatabaseAsync(string name)
    {
        await using var db = _first.CreateDbContext();
        await db.Users.Where(u => u.Email == Doctor).ExecuteUpdateAsync(s => s.SetProperty(u => u.FullName, name), Ct);
    }

    private static async Task<HttpClient> LoginAsync(AuthHostFactory factory)
    {
        var client = factory.CreateClient();
        (await client.PostAsJsonAsync(
            new Uri("/api/auth/login", UriKind.Relative),
            new { email = Doctor, password = AuthTests.DoctorPassword },
            Ct)).EnsureSuccessStatusCode();
        return client;
    }

    private static Task<JsonElement> MeAsync(HttpClient client) =>
        client.GetFromJsonAsync<JsonElement>(new Uri("/api/auth/me", UriKind.Relative), Ct);
}
