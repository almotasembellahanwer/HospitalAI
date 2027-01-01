using System.Collections.Concurrent;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HospitalAI.Modules.Copilot.Application;
using HospitalAI.Modules.Copilot.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace HospitalAI.Modules.Copilot.Tests;

public sealed class VisitIndexFixture : IAsyncLifetime
{
    public PostgresFixture Postgres { get; } = new();
    public RedisFixture Redis { get; } = new();

    public async ValueTask InitializeAsync() =>
        await Task.WhenAll(Postgres.InitializeAsync().AsTask(), Redis.InitializeAsync().AsTask());

    public async ValueTask DisposeAsync()
    {
        await Redis.DisposeAsync();
        await Postgres.DisposeAsync();
    }
}

public sealed class VisitIndexWorkerTests(VisitIndexFixture fixture) : IClassFixture<VisitIndexFixture>
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_signed_visit_is_indexed_without_a_question_or_an_audit_row_and_a_draft_is_never_sent()
    {
        using var ai = new StubAiService();
        var system = await NewSystemAsync();
        await using var host = system.Host(ai);
        using var doctor = await LoginAsync(host);
        var patient = await CreatePatientAsync(doctor);
        await CreateVisitAsync(doctor, patient, "a draft");

        var visit = await SignedVisitAsync(doctor, patient, "cough");

        await UntilIndexedAsync(host, visit);
        Assert.All(ai.Sent, request => Assert.Equal("/v1/embeddings", request.Path));
        Assert.DoesNotContain(ai.Sent, request => request.Body.Contains("a draft", StringComparison.Ordinal));
        await using var scope = host.Services.CreateAsyncScope();
        Assert.Empty(await scope.ServiceProvider.GetRequiredService<CopilotDbContext>().AiAuditLogs.ToListAsync(Ct));
    }

    [Fact]
    public async Task After_the_worker_indexed_a_visit_a_question_embeds_only_itself()
    {
        using var ai = new StubAiService();
        var system = await NewSystemAsync();
        await using var host = system.Host(ai);
        using var doctor = await LoginAsync(host);
        var patient = await CreatePatientAsync(doctor);
        await UntilIndexedAsync(host, await SignedVisitAsync(doctor, patient, "cough"));
        ai.Sent.Clear();

        var job = await AskAsync(doctor, patient);

        Assert.Equal("Completed", job.Status);
        Assert.Equal(["/v1/embeddings", "/v1/answers/patient-question"], ai.Sent.Select(r => r.Path));
        Assert.Equal(["Since when?"], Texts(ai.Sent[0]));
    }

    [Fact]
    public async Task With_the_worker_off_a_question_still_indexes_what_it_needs()
    {
        using var ai = new StubAiService();
        var system = await NewSystemAsync();
        await using var host = system.Host(ai, settings: ("VisitIndexing:Enabled", "false"));
        using var doctor = await LoginAsync(host);
        var patient = await CreatePatientAsync(doctor);
        var visit = await SignedVisitAsync(doctor, patient, "cough");
        await SeveralPassesAsync();
        Assert.Empty(ai.Sent);

        var job = await AskAsync(doctor, patient);

        Assert.Equal("Completed", job.Status);
        Assert.Equal(
            ["/v1/embeddings", "/v1/embeddings", "/v1/answers/patient-question"], ai.Sent.Select(r => r.Path));
        Assert.Equal(["cough", "cough", "cough", "cough"], Texts(ai.Sent[0]));
        Assert.True(await IsIndexedAsync(host, visit));
    }

    [Fact]
    public async Task Older_visits_are_all_indexed_newest_first_and_then_nothing_more_is_sent()
    {
        using var ai = new StubAiService();
        var system = await NewSystemAsync();
        var visits = await SeedAsync(system, ai, "first", "second", "third", "fourth", "fifth");
        await using var host = system.Host(ai, settings: ("VisitIndexing:PageSize", "2"));

        await UntilIndexedAsync(host, visits);

        await SeveralPassesAsync();
        Assert.Equal(["fifth", "fourth", "third", "second", "first"], ai.Sent.Select(FirstText));
    }

    [Fact]
    public async Task A_draft_signed_after_newer_visits_were_indexed_is_indexed_too()
    {
        using var ai = new StubAiService();
        var system = await NewSystemAsync();
        await using var host = system.Host(ai, settings: ("VisitIndexing:PageSize", "2"));
        using var doctor = await LoginAsync(host);
        await SeveralPassesAsync();
        Assert.Empty(ai.Sent);
        var patient = await CreatePatientAsync(doctor);
        var old = await CreateVisitAsync(doctor, patient, "raw");
        Guid[] newer =
        [
            await SignedVisitAsync(doctor, patient, "one"),
            await SignedVisitAsync(doctor, patient, "two"),
            await SignedVisitAsync(doctor, patient, "three"),
        ];
        await UntilIndexedAsync(host, newer);

        await SignAsync(doctor, old, "old");

        await UntilIndexedAsync(host, old);
        Assert.Equal(4, ai.Sent.Count);
    }

    [Fact]
    public async Task A_changed_embedding_model_indexes_every_visit_again()
    {
        using var ai = new StubAiService();
        var system = await NewSystemAsync();
        var visits = await SeedAsync(system, ai, "first", "second");
        await using (var before = system.Host(ai))
        {
            using var client = before.CreateClient();
            await UntilIndexedAsync(before, visits);
        }

        ai.Reset();
        await using var after = system.Host(ai, settings: ("AiService:EmbeddingModel", "other-model"));
        using var started = after.CreateClient();

        await UntilAsync(async () =>
            await IsIndexedAsync(after, visits[0], "other-model") && await IsIndexedAsync(after, visits[1], "other-model"));
        Assert.Equal(["second", "first"], ai.Sent.Select(FirstText));
    }

    [Fact]
    public async Task Two_copies_index_each_visit_once()
    {
        using var ai = new StubAiService();
        var system = await NewSystemAsync();
        var visits = await SeedAsync(system, ai, "1", "2", "3", "4", "5", "6");
        ai.Override = async token =>
        {
            var request = ai.Sent[^1];
            await Task.Delay(100, token);
            return StubAiService.Embeddings(request.Body);
        };

        await using var first = system.Host(ai);
        await using var second = system.Host(ai);
        using var one = first.CreateClient();
        using var two = second.CreateClient();

        await UntilIndexedAsync(first, visits);
        await SeveralPassesAsync();
        Assert.Equal(6, ai.Sent.Count);
    }

    [Fact]
    public async Task The_lock_is_renewed_while_one_visit_takes_longer_than_it_lasts()
    {
        using var ai = new StubAiService();
        var system = await NewSystemAsync();
        var visits = await SeedAsync(system, ai, "slow");
        var embedding = Block(ai);
        await using var host = system.Host(ai, settings: ("VisitIndexing:LockDuration", "00:00:00.600"));
        using var client = host.CreateClient();
        await embedding.Entered;
        var owner = await LockAsync(system);

        var elapsed = Stopwatch.StartNew();
        while (elapsed.Elapsed < TimeSpan.FromSeconds(2))
        {
            Assert.Equal(owner, await LockAsync(system));
            await Task.Delay(50, Ct);
        }

        embedding.Release();
        await UntilIndexedAsync(host, visits);
        Assert.Single(ai.Sent);
    }

    [Fact]
    public async Task A_copy_that_lost_its_lock_stops_the_visit()
    {
        using var ai = new StubAiService();
        var system = await NewSystemAsync();
        var visits = await SeedAsync(system, ai, "slow");
        var embedding = Block(ai);
        await using var host = system.Host(ai, settings: ("VisitIndexing:LockDuration", "00:00:00.600"));
        using var client = host.CreateClient();
        await embedding.Entered;

        await TakeLockAsync(system);

        await embedding.Cancelled;
        Assert.False(await IsIndexedAsync(host, visits[0]));

        embedding.Release();
        await fixture.Redis.Connection.GetDatabase().KeyDeleteAsync(system.LockKey);
        await UntilIndexedAsync(host, visits);
    }

    [Fact]
    public async Task A_copy_that_lost_its_lock_unnoticed_saves_nothing()
    {
        using var ai = new StubAiService();
        var system = await NewSystemAsync();
        var visits = await SeedAsync(system, ai, "slow");
        var embedding = Block(ai);
        await using var host = system.Host(ai);
        using var client = host.CreateClient();
        await embedding.Entered;

        await TakeLockAsync(system);
        embedding.Release();

        await UntilAsync(() => Task.FromResult(system.Logs.Any(l => l.Contains("lost its lock", StringComparison.Ordinal))));
        Assert.False(await IsIndexedAsync(host, visits[0]));
    }

    [Fact]
    public async Task A_copy_that_stops_saves_nothing_of_its_visit_and_another_one_continues()
    {
        using var ai = new StubAiService();
        var system = await NewSystemAsync();
        var visits = await SeedAsync(system, ai, "slow");
        var embedding = Block(ai);
        await using (var stopping = system.Host(ai))
        {
            using var client = stopping.CreateClient();
            await embedding.Entered;
        }

        Assert.Null(await LockAsync(system));
        await using var next = system.Host(ai);
        using var started = next.CreateClient();
        await UntilAsync(() => Task.FromResult(ai.Sent.Count == 2));
        Assert.False(await IsIndexedAsync(next, visits[0]));

        embedding.Release();
        await UntilIndexedAsync(next, visits);
    }

    [Fact]
    public async Task A_visit_that_fails_waits_while_the_others_are_indexed()
    {
        using var ai = new StubAiService();
        var system = await NewSystemAsync();
        var visits = await SeedAsync(system, ai, "older", "poison", "newer");
        ai.Override = _ => Task.FromResult(ai.Sent[^1].Body.Contains("poison", StringComparison.Ordinal)
            ? StubAiService.Json("""{"code":"embedding_rejected"}""", HttpStatusCode.BadGateway)
            : StubAiService.Embeddings(ai.Sent[^1].Body));
        var outcomes = new ConcurrentQueue<string>();
        var durations = new ConcurrentQueue<double>();
        using var metrics = ListenToMetrics(outcomes, durations);
        await using var host = system.Host(ai);
        using var client = host.CreateClient();

        await UntilIndexedAsync(host, visits[0], visits[2]);
        await SeveralPassesAsync();

        Assert.False(await IsIndexedAsync(host, visits[1]));
        Assert.Equal(3, ai.Sent.Count);
        Assert.Equal(["Completed", "Failed", "Completed"], outcomes);
        Assert.Equal(3, durations.Count);
        Assert.Contains(system.Logs, l => l.Contains($"{visits[1]} could not be indexed: embedding_rejected", StringComparison.Ordinal));
        Assert.DoesNotContain(system.Logs, l => l.Contains("poison", StringComparison.Ordinal));
    }

    [Fact]
    public async Task An_open_circuit_ends_the_pass_without_counting_the_visits_not_tried()
    {
        using var ai = new StubAiService();
        var system = await NewSystemAsync();
        var visits = await SeedAsync(system, ai, "first", "second", "third");
        var down = true;
        ai.Override = _ => Task.FromResult(Volatile.Read(ref down)
            ? StubAiService.Json("""{"code":"provider_unavailable"}""", HttpStatusCode.ServiceUnavailable)
            : StubAiService.Embeddings(ai.Sent[^1].Body));
        await using var host = system.Host(ai, circuitMinimumCalls: 3);
        using var client = host.CreateClient();
        await UntilAsync(() => Task.FromResult(system.Logs.Any(l => l.Contains("could not be indexed", StringComparison.Ordinal))));
        await SeveralPassesAsync();

        Volatile.Write(ref down, false);

        await UntilIndexedAsync(host, visits[0], visits[1]);
        Assert.False(await IsIndexedAsync(host, visits[2]));
        Assert.Single(system.Logs, l => l.Contains("could not be indexed", StringComparison.Ordinal));
    }

    [Fact]
    public async Task No_new_visit_is_started_while_an_ai_job_is_queued_or_running()
    {
        using var ai = new StubAiService();
        var system = await NewSystemAsync();
        var visits = await SeedAsync(system, ai, "older", "newer");
        var embedding = Block(ai);
        await using var host = system.Host(ai, settings: ("AiJobs:RunWorker", "false"));
        using var doctor = await LoginAsync(host);
        await embedding.Entered;

        var draft = await CreateVisitAsync(doctor, await CreatePatientAsync(doctor), "raw");
        (await doctor.PostAsync(Url($"/api/visits/{draft}/ai/soap-draft"), null, Ct)).EnsureSuccessStatusCode();
        embedding.Release();

        await UntilIndexedAsync(host, visits[1]);
        await SeveralPassesAsync();
        Assert.Single(ai.Sent);

        var jobs = host.Services.GetRequiredService<IAiJobStore>();
        var lease = await jobs.ClaimAsync();
        Assert.NotNull(lease);
        await SeveralPassesAsync();
        Assert.Single(ai.Sent);

        await jobs.CompleteAsync(lease, "{}");
        await UntilIndexedAsync(host, visits[0]);
    }

    [Fact]
    public async Task A_visit_a_question_indexed_first_is_dropped_without_an_error()
    {
        using var ai = new StubAiService();
        var system = await NewSystemAsync();
        var patientAndVisit = await SeedPatientAsync(system, ai);
        var embedding = Block(ai);
        var outcomes = new ConcurrentQueue<string>();
        using var metrics = ListenToMetrics(outcomes, new ConcurrentQueue<double>());
        await using var host = system.Host(ai);
        using var client = host.CreateClient();
        await embedding.Entered;

        ai.Override = null;
        await using (var scope = host.Services.CreateAsyncScope())
        {
            var result = await scope.ServiceProvider.GetRequiredService<VisitIndexer>()
                .IndexAsync(patientAndVisit.Patient, patientAndVisit.Visit, Ct);
            Assert.True(result.IsSuccess);
        }

        embedding.Release();

        await UntilAsync(() => Task.FromResult(!outcomes.IsEmpty));
        Assert.Equal(["Completed"], outcomes);
    }

    [Fact]
    public async Task A_redis_failure_or_a_lost_table_only_makes_the_worker_wait()
    {
        using var ai = new StubAiService();
        var system = await NewSystemAsync();
        var visits = await SeedAsync(system, ai, "cough");
        var redis = fixture.Redis.Connection.GetDatabase();
        var queued = $"{{{system.Prefix}}}:queued";
        await redis.StringSetAsync(queued, "not a set");
        await using var host = system.Host(ai);
        using var doctor = await LoginAsync(host);
        await UntilAsync(() => Task.FromResult(system.Logs.Any(l => l.Contains("RedisServerException", StringComparison.Ordinal))));

        await using (var scope = host.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<CopilotDbContext>().Database;
            await db.ExecuteSqlRawAsync("""ALTER TABLE copilot."VisitPassages" RENAME TO "Gone" """, Ct);
            await redis.KeyDeleteAsync(queued);
            await UntilAsync(() => Task.FromResult(system.Logs.Any(l => l.Contains("PostgresException", StringComparison.Ordinal))));
            Assert.Empty(ai.Sent);
            await CreatePatientAsync(doctor);
            await db.ExecuteSqlRawAsync("""ALTER TABLE copilot."Gone" RENAME TO "VisitPassages" """, Ct);
        }

        await UntilIndexedAsync(host, visits);
    }

    [Fact]
    public async Task Switched_off_the_worker_sends_nothing()
    {
        using var ai = new StubAiService();
        var system = await NewSystemAsync();
        await using var host = system.Host(ai, settings: ("VisitIndexing:Enabled", "false"));
        using var doctor = await LoginAsync(host);
        await SignedVisitAsync(doctor, await CreatePatientAsync(doctor), "cough");

        await SeveralPassesAsync();

        Assert.Empty(ai.Sent);
    }

    [Theory]
    [InlineData("VisitIndexing:Interval", "00:00:00")]
    [InlineData("VisitIndexing:Interval", "-00:00:01")]
    [InlineData("VisitIndexing:LockDuration", "00:00:00")]
    public async Task A_duration_of_zero_or_less_stops_the_start_and_names_the_setting(string setting, string value)
    {
        using var ai = new StubAiService();
        var system = await NewSystemAsync();
        await using var host = system.Host(ai, settings: (setting, value));

        var failure = Assert.ThrowsAny<Exception>(() => host.CreateClient());

        Assert.Contains(setting, failure.ToString(), StringComparison.Ordinal);
    }

    private static Task<JobView> AskAsync(HttpClient doctor, Guid patient) =>
        JobClient.FinishedAsync(
            doctor, doctor.PostAsJsonAsync(Url($"/api/patients/{patient}/ai/questions"), new { question = "Since when?" }, Ct), Ct);

    private static string[] Texts(SentRequest request)
    {
        using var body = JsonDocument.Parse(request.Body);
        return [.. body.RootElement.GetProperty("texts").EnumerateArray().Select(t => t.GetString()!)];
    }

    private static async Task<Guid[]> SeedAsync(IndexedSystem system, StubAiService ai, params string[] sections)
    {
        await using var host = system.Host(ai, settings: ("VisitIndexing:Enabled", "false"));
        using var doctor = await LoginAsync(host);
        var patient = await CreatePatientAsync(doctor);
        var visits = new List<Guid>();
        foreach (var section in sections)
        {
            visits.Add(await SignedVisitAsync(doctor, patient, section));
        }

        return [.. visits];
    }

    private static async Task<(Guid Patient, Guid Visit)> SeedPatientAsync(IndexedSystem system, StubAiService ai)
    {
        await using var host = system.Host(ai, settings: ("VisitIndexing:Enabled", "false"));
        using var doctor = await LoginAsync(host);
        var patient = await CreatePatientAsync(doctor);
        return (patient, await SignedVisitAsync(doctor, patient, "cough"));
    }

    private static BlockedCall Block(StubAiService ai)
    {
        var call = new BlockedCall();
        ai.Override = async token =>
        {
            var request = ai.Sent[^1];
            await call.WaitAsync(token);
            return StubAiService.Embeddings(request.Body);
        };
        return call;
    }

    private static MeterListener ListenToMetrics(ConcurrentQueue<string> outcomes, ConcurrentQueue<double> durations)
    {
        var listener = new MeterListener
        {
            InstrumentPublished = (instrument, listening) =>
            {
                if (instrument.Name.StartsWith("ai.index.", StringComparison.Ordinal))
                {
                    listening.EnableMeasurementEvents(instrument);
                }
            },
        };
        listener.SetMeasurementEventCallback<long>((_, _, tags, _) => outcomes.Enqueue((string)tags[0].Value!));
        listener.SetMeasurementEventCallback<double>((_, value, _, _) => durations.Enqueue(value));
        listener.Start();
        return listener;
    }

    private static async Task<HttpClient> LoginAsync(WebApplicationFactory<Program> host)
    {
        var client = host.CreateClient();
        (await client.PostAsJsonAsync(
            Url("/api/auth/login"), new { email = "doctor@hospital.local", password = "Doctor-Pass-1!" }, Ct))
            .EnsureSuccessStatusCode();
        return client;
    }

    private static string FirstText(SentRequest request)
    {
        using var body = JsonDocument.Parse(request.Body);
        return body.RootElement.GetProperty("texts")[0].GetString()!;
    }

    private static Task SeveralPassesAsync() => Task.Delay(500, Ct);

    private static Task UntilIndexedAsync(WebApplicationFactory<Program> host, params Guid[] visits) =>
        UntilAsync(async () =>
        {
            foreach (var visit in visits)
            {
                if (!await IsIndexedAsync(host, visit))
                {
                    return false;
                }
            }

            return true;
        });

    private async Task<string?> LockAsync(IndexedSystem system) =>
        await fixture.Redis.Connection.GetDatabase().StringGetAsync(system.LockKey);

    private Task<bool> TakeLockAsync(IndexedSystem system) =>
        fixture.Redis.Connection.GetDatabase().StringSetAsync(system.LockKey, "another copy", TimeSpan.FromMinutes(5));

    private async Task<IndexedSystem> NewSystemAsync() =>
        new(await fixture.Postgres.CreateDatabaseAsync(), fixture.Redis.ConnectionString, Guid.NewGuid().ToString("N"));

    private static async Task<bool> IsIndexedAsync(WebApplicationFactory<Program> host, Guid visit, string model = "bge-m3")
    {
        await using var scope = host.Services.CreateAsyncScope();
        var index = scope.ServiceProvider.GetRequiredService<IPassageIndex>();
        return (await index.GetIndexedVisitIdsAsync([visit], model, Ct)).Contains(visit);
    }

    private static async Task UntilAsync(Func<Task<bool>> reached)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        limit.CancelAfter(TimeSpan.FromSeconds(20));
        while (!await reached())
        {
            await Task.Delay(30, limit.Token);
        }
    }

    private static async Task<Guid> CreatePatientAsync(HttpClient doctor) =>
        await IdAsync(await doctor.PostAsJsonAsync(
            Url("/api/patients"), new { firstName = "Sara", lastName = "Haddad", dateOfBirth = "1990-03-04", sex = "Female" }, Ct));

    private static async Task<Guid> CreateVisitAsync(HttpClient doctor, Guid patient, string rawNotes) =>
        await IdAsync(await doctor.PostAsJsonAsync(Url("/api/visits"), new { patientId = patient, rawNotes }, Ct));

    private static async Task<Guid> SignedVisitAsync(HttpClient doctor, Guid patient, string section)
    {
        var visit = await CreateVisitAsync(doctor, patient, "raw");
        await SignAsync(doctor, visit, section);
        return visit;
    }

    private static async Task SignAsync(HttpClient doctor, Guid visit, string section)
    {
        var update = new
        {
            version = await VersionAsync(doctor, visit),
            rawNotes = "raw",
            subjective = section,
            objective = section,
            assessment = section,
            plan = section,
        };
        (await doctor.PutAsJsonAsync(Url($"/api/visits/{visit}"), update, Ct)).EnsureSuccessStatusCode();
        var sign = new { version = await VersionAsync(doctor, visit) };
        (await doctor.PostAsJsonAsync(Url($"/api/visits/{visit}/sign"), sign, Ct)).EnsureSuccessStatusCode();
    }

    private static async Task<uint> VersionAsync(HttpClient doctor, Guid visit) =>
        (await doctor.GetFromJsonAsync<JsonElement>(Url($"/api/visits/{visit}"), Ct)).GetProperty("version").GetUInt32();

    private static async Task<Guid> IdAsync(HttpResponseMessage response)
    {
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid();
    }

    private static Uri Url(string path) => new(path, UriKind.Relative);

    private sealed record IndexedSystem(string Database, string Redis, string Prefix)
    {
        public ConcurrentQueue<string> Logs { get; } = new();

        public string LockKey => $"{{{Prefix}-index}}:lock";

        public WebApplicationFactory<Program> Host(
            StubAiService ai, int circuitMinimumCalls = 100_000, params (string Key, string Value)[] settings)
        {
            var all = new Dictionary<string, string>
            {
                ["VisitIndexing:Enabled"] = "true",
                ["VisitIndexing:Interval"] = "00:00:00.050",
                ["VisitIndexing:KeyPrefix"] = $"{Prefix}-index",
                ["AiJobs:KeyPrefix"] = Prefix,
                ["RateLimits:LoginPerAddressPerMinute"] = "100000",
                ["RateLimits:LoginPerAccountPerFiveMinutes"] = "100000",
            };
            foreach (var (key, value) in settings)
            {
                all[key] = value;
            }

            return new CopilotHostFactory(Database, Redis, ai, circuitMinimumCalls) { Settings = all }
                .WithWebHostBuilder(builder => builder.ConfigureTestServices(
                    services => services.AddSingleton<ILoggerProvider>(new CollectedLogs(Logs))));
        }
    }

    private sealed class BlockedCall
    {
        private readonly TaskCompletionSource _entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _cancelled = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _released = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task Entered => _entered.Task.WaitAsync(TimeSpan.FromSeconds(20), Ct);

        public Task Cancelled => _cancelled.Task.WaitAsync(TimeSpan.FromSeconds(20), Ct);

        public void Release() => _released.TrySetResult();

        public async Task WaitAsync(CancellationToken token)
        {
            _entered.TrySetResult();
            try
            {
                await _released.Task.WaitAsync(token);
            }
            catch (OperationCanceledException)
            {
                _cancelled.TrySetResult();
                throw;
            }
        }
    }

    private sealed class CollectedLogs(ConcurrentQueue<string> lines) : ILoggerProvider, ILogger
    {
        public ILogger CreateLogger(string categoryName) => this;

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Warning;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            lines.Enqueue(formatter(state, exception) + exception);

        public void Dispose()
        {
        }
    }
}

public sealed class VisitRetryWaitsTests
{
    [Fact]
    public void The_wait_starts_at_a_minute_doubles_up_to_an_hour_and_starts_again_after_a_success()
    {
        var clock = new ManualTimeProvider();
        var waits = new VisitRetryWaits(clock);
        var visit = Guid.NewGuid();

        foreach (var minutes in new[] { 1, 2, 4, 8, 16, 32, 60, 60 })
        {
            AssertWaits(minutes);
        }

        waits.Succeeded(visit);
        AssertWaits(1);
        Assert.False(waits.IsWaiting(Guid.NewGuid()));

        void AssertWaits(int minutes)
        {
            waits.Failed(visit);
            clock.Now += TimeSpan.FromMinutes(minutes) - TimeSpan.FromSeconds(1);
            Assert.True(waits.IsWaiting(visit));
            clock.Now += TimeSpan.FromSeconds(1);
            Assert.False(waits.IsWaiting(visit));
        }
    }

    private sealed class ManualTimeProvider : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = DateTimeOffset.UnixEpoch;

        public override DateTimeOffset GetUtcNow() => Now;
    }
}
