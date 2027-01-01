using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HospitalAI.Shared.Infrastructure.RateLimiting;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using StackExchange.Redis;
using Testcontainers.Redis;

namespace HospitalAI.Host.Tests;

public sealed class RateLimitFixture : IAsyncLifetime
{
    private readonly PostgresFixture _postgres = new();
    private readonly RedisContainer _redis = new RedisBuilder("redis:8-alpine").Build();
    private string _database = null!;
    private int _redisDatabase;

    public async ValueTask InitializeAsync()
    {
        await Task.WhenAll(_postgres.InitializeAsync().AsTask(), _redis.StartAsync());
        _database = await _postgres.CreateDatabaseAsync();
    }

    public async ValueTask DisposeAsync()
    {
        await _redis.DisposeAsync();
        await _postgres.DisposeAsync();
    }

    public Task<string> NewDatabaseAsync() => _postgres.CreateDatabaseAsync();

    public string NewRedis() => $"{_redis.GetConnectionString()},defaultDatabase={Interlocked.Increment(ref _redisDatabase)}";

    public WebApplicationFactory<Program> CreateHost(string redis, params (string Name, int Value)[] limits) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ConnectionStrings:Default", _database);
            builder.UseSetting("ConnectionStrings:Redis", redis);
            builder.UseSetting("AiJobs:RunWorker", "false");
            builder.UseSetting("VisitIndexing:Enabled", "false");
            builder.UseSetting("Seed:AdminPassword", RateLimitingTests.Password);
            builder.UseSetting("Seed:DoctorPassword", RateLimitingTests.Password);
            foreach (var (name, value) in limits)
            {
                builder.UseSetting($"RateLimits:{name}", value.ToString(System.Globalization.CultureInfo.InvariantCulture));
            }
        });
}

public sealed class RateLimitingTests(RateLimitFixture fixture) : IClassFixture<RateLimitFixture>
{
    public const string Password = "Correct-Pass-1!";
    private const string Doctor = "doctor@hospital.local";
    private const string Admin = "admin@hospital.local";
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_ai_limit_is_shared_by_every_instance_and_leaves_other_requests_alone()
    {
        var redis = fixture.NewRedis();
        await using var first = fixture.CreateHost(redis, ("AiPerUserPerMinute", 3));
        await using var second = fixture.CreateHost(redis, ("AiPerUserPerMinute", 3));
        using var one = await LoggedInAsync(first, Doctor);
        using var two = await LoggedInAsync(second, Doctor);

        Assert.Equal(HttpStatusCode.NotFound, (await DraftAsync(one)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await DraftAsync(two)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await DraftAsync(one)).StatusCode);

        await AssertLimitedAsync(await DraftAsync(one), 20);
        await AssertLimitedAsync(await DraftAsync(two), 20);
        Assert.Equal(HttpStatusCode.OK, (await MeAsync(two)).StatusCode);
    }

    [Fact]
    public async Task One_user_reaching_the_general_limit_does_not_affect_another()
    {
        await using var host = fixture.CreateHost(fixture.NewRedis(), ("PerUserPerMinute", 5));
        using var doctor = await LoggedInAsync(host, Doctor);
        using var admin = await LoggedInAsync(host, Admin);
        for (var i = 0; i < 5; i++)
        {
            Assert.Equal(HttpStatusCode.OK, (await MeAsync(doctor)).StatusCode);
        }

        await AssertLimitedAsync(await MeAsync(doctor), 12);
        Assert.Equal(HttpStatusCode.OK, (await MeAsync(admin)).StatusCode);
        for (var i = 0; i < 10; i++)
        {
            Assert.Equal(HttpStatusCode.OK, (await doctor.GetAsync(Url("/health"), Ct)).StatusCode);
        }
    }

    [Theory]
    [InlineData(Doctor)]
    [InlineData("nobody@hospital.local")]
    public async Task Guessing_a_password_is_stopped_and_other_accounts_can_still_sign_in(string email)
    {
        var redis = fixture.NewRedis();
        await using var first = fixture.CreateHost(redis, ("LoginPerAccountPerFiveMinutes", 3));
        await using var second = fixture.CreateHost(redis, ("LoginPerAccountPerFiveMinutes", 3));
        using var one = first.CreateClient();
        using var two = second.CreateClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(one, email, "wrong")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(two, email, "wrong")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(one, $" {email.ToUpperInvariant()} ".Trim(), "wrong")).StatusCode);

        await AssertLimitedAsync(await LoginAsync(two, email, Password), 100);
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(one, Admin, Password)).StatusCode);
    }

    [Fact]
    public async Task One_address_cannot_try_many_accounts()
    {
        await using var host = fixture.CreateHost(fixture.NewRedis(), ("LoginPerAddressPerMinute", 4));
        using var client = host.CreateClient();
        for (var i = 0; i < 4; i++)
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(client, $"user{i}@hospital.local", "wrong")).StatusCode);
        }

        await AssertLimitedAsync(await LoginAsync(client, "user5@hospital.local", "wrong"), 15);
    }

    [Fact]
    public async Task Exactly_the_allowed_number_gets_through_at_once_and_the_limit_refills()
    {
        await using var redis = await ConnectionMultiplexer.ConnectAsync(fixture.NewRedis());
        var limiter = new RequestLimiter(redis);
        var hourly = new RequestLimit(10, TimeSpan.FromHours(1));

        var waits = await Task.WhenAll(Enumerable.Range(0, 50).Select(_ => limiter.TakeAsync("burst", hourly)));
        Assert.Equal(10, waits.Count(w => w is null));

        var quick = new RequestLimit(2, TimeSpan.FromSeconds(2));
        Assert.Null(await limiter.TakeAsync("refill", quick));
        Assert.Null(await limiter.TakeAsync("refill", quick));
        var wait = await limiter.TakeAsync("refill", quick);
        Assert.InRange(wait!.Value, TimeSpan.FromMilliseconds(1), TimeSpan.FromSeconds(1));
        await Task.Delay(wait.Value + TimeSpan.FromMilliseconds(50), Ct);
        Assert.Null(await limiter.TakeAsync("refill", quick));
    }

    private static async Task<HttpClient> LoggedInAsync(WebApplicationFactory<Program> host, string email)
    {
        var client = host.CreateClient();
        Assert.Equal(HttpStatusCode.OK, (await LoginAsync(client, email, Password)).StatusCode);
        return client;
    }

    private static Task<HttpResponseMessage> LoginAsync(HttpClient client, string email, string password) =>
        client.PostAsJsonAsync(Url("/api/auth/login"), new { email, password }, Ct);

    private static Task<HttpResponseMessage> MeAsync(HttpClient client) => client.GetAsync(Url("/api/auth/me"), Ct);

    private static Task<HttpResponseMessage> DraftAsync(HttpClient client) =>
        client.PostAsync(Url($"/api/visits/{Guid.NewGuid()}/ai/soap-draft"), null, Ct);

    private static async Task AssertLimitedAsync(HttpResponseMessage response, int longestWaitSeconds)
    {
        Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
        Assert.InRange(response.Headers.RetryAfter!.Delta!.Value, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(longestWaitSeconds));
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("rate_limited", (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString());
    }

    private static Uri Url(string path) => new(path, UriKind.Relative);
}
