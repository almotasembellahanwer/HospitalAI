using System.Net;
using System.Net.Http.Json;
using System.Net.ServerSentEvents;
using System.Text.Json;
using HospitalAI.Modules.Copilot.Application;
using HospitalAI.Modules.Copilot.Domain;
using HospitalAI.Modules.Copilot.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace HospitalAI.Modules.Copilot.Tests;

public sealed class AiJobApiTests : IClassFixture<CopilotFixture>
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;
    private readonly CopilotFixture _api;

    public AiJobApiTests(CopilotFixture api)
    {
        _api = api;
        _api.Ai.Reset();
    }

    [Fact]
    public async Task One_job_runs_at_a_time_and_events_show_the_progress()
    {
        var release = HoldAi();
        var first = await EnqueueAsync(await CreateVisitAsync());
        await JobClient.UntilAsync(_api.Doctor, first, j => j.Status == "Running", Ct);
        var second = await EnqueueAsync(await CreateVisitAsync());

        var seen = new List<JobView>();
        await using var stream = await _api.Doctor.GetStreamAsync(Url($"/api/ai/jobs/{second}/events"), Ct);
        await foreach (var item in SseParser.Create(stream, (_, data) => JsonSerializer.Deserialize<JobView>(data, JsonSerializerOptions.Web)!).EnumerateAsync(Ct))
        {
            seen.Add(item.Data);
            if (seen.Count == 1)
            {
                Assert.Single(_api.Ai.Sent);
                release.SetResult();
            }
        }

        Assert.Equal(("Queued", 1), (seen[0].Status, seen[0].Position));
        Assert.Equal("Completed", seen[^1].Status);
        Assert.Equal("P", seen[^1].Result!.Value.GetProperty("plan").GetString());
        Assert.Equal(2, _api.Ai.Sent.Count);
    }

    [Fact]
    public async Task Repeating_a_request_with_its_key_calls_the_model_once()
    {
        var visitId = await CreateVisitAsync();
        var key = Guid.NewGuid().ToString();

        var ids = new HashSet<Guid>();
        for (var i = 0; i < 3; i++)
        {
            ids.Add(await JobClient.AcceptedIdAsync(await PostDraftAsync(visitId, key), Ct));
        }

        await JobClient.UntilAsync(_api.Doctor, Assert.Single(ids), j => j.Status == "Completed", Ct);
        Assert.Single(_api.Ai.Sent);
        await AssertProblemAsync(await PostDraftAsync(await CreateVisitAsync(), key), HttpStatusCode.Conflict, "ai_jobs.key_reused");
        Assert.Equal(HttpStatusCode.BadRequest, (await PostDraftAsync(visitId, new string('k', 101))).StatusCode);
    }

    [Fact]
    public async Task Jobs_are_visible_only_to_the_doctor_who_started_them()
    {
        var store = _api.Factory.Services.GetRequiredService<IAiJobStore>();
        var other = (await store.EnqueueAsync(new AiJobRequest(Guid.NewGuid(), AiOperation.Summary, Guid.NewGuid()), null)).Value;

        foreach (var id in new[] { other, Guid.NewGuid() })
        {
            await AssertProblemAsync(await _api.Doctor.GetAsync(Url($"/api/ai/jobs/{id}"), Ct), HttpStatusCode.NotFound, "ai_jobs.not_found");
            await AssertProblemAsync(await _api.Doctor.GetAsync(Url($"/api/ai/jobs/{id}/events"), Ct), HttpStatusCode.NotFound, "ai_jobs.not_found");
        }
    }

    [Fact]
    public async Task A_visit_signed_while_its_draft_waits_fails_the_job()
    {
        var release = HoldAi();
        var blocking = await EnqueueAsync(await CreateVisitAsync());
        await JobClient.UntilAsync(_api.Doctor, blocking, j => j.Status == "Running", Ct);
        var visitId = await CreateVisitAsync();
        var waiting = await EnqueueAsync(visitId);
        await SignAsync(visitId);
        release.SetResult();

        var job = await JobClient.UntilAsync(_api.Doctor, waiting, j => j.Status is "Completed" or "Failed", Ct);

        Assert.Equal(("Failed", "visits.already_signed"), (job.Status, job.ErrorCode));
        Assert.Single(_api.Ai.Sent);
    }

    private TaskCompletionSource HoldAi()
    {
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _api.Ai.Override = async token =>
        {
            await release.Task.WaitAsync(token);
            return StubAiService.Json(StubAiService.DraftJson);
        };
        return release;
    }

    private async Task<Guid> EnqueueAsync(Guid visitId) =>
        await JobClient.AcceptedIdAsync(await PostDraftAsync(visitId, null), Ct);

    private async Task<HttpResponseMessage> PostDraftAsync(Guid visitId, string? key)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, Url($"/api/visits/{visitId}/ai/soap-draft"));
        if (key is not null)
        {
            request.Headers.Add("Idempotency-Key", key);
        }

        return await _api.Doctor.SendAsync(request, Ct);
    }

    private Task<Guid> CreateVisitAsync() => TestData.CreateVisitAsync(_api.Doctor, Ct);

    private async Task SignAsync(Guid visitId)
    {
        var version = await VersionAsync(visitId);
        (await _api.Doctor.PutAsJsonAsync(
            Url($"/api/visits/{visitId}"),
            new { version, rawNotes = "raw", subjective = "S", objective = "O", assessment = "A", plan = "P" },
            Ct)).EnsureSuccessStatusCode();
        (await _api.Doctor.PostAsJsonAsync(
            Url($"/api/visits/{visitId}/sign"), new { version = await VersionAsync(visitId) }, Ct)).EnsureSuccessStatusCode();
    }

    private async Task<uint> VersionAsync(Guid visitId) =>
        (await _api.Doctor.GetFromJsonAsync<JsonElement>(Url($"/api/visits/{visitId}"), Ct)).GetProperty("version").GetUInt32();

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode expected, string code)
    {
        Assert.Equal(expected, response.StatusCode);
        Assert.Equal(code, (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString());
    }

    private static Uri Url(string path) => new(path, UriKind.Relative);
}

public sealed class AiJobShutdownTests
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Stopping_an_instance_puts_its_job_back_for_another_one()
    {
        await using var redis = new RedisFixture();
        await redis.InitializeAsync();
        var postgres = new PostgresFixture();
        await postgres.InitializeAsync();
        var database = await postgres.CreateDatabaseAsync();

        try
        {
            var started = new TaskCompletionSource();
            using var ai = new StubAiService();
            ai.Override = async token =>
            {
                started.TrySetResult();
                await Task.Delay(Timeout.Infinite, token);
                return new HttpResponseMessage();
            };
            Guid jobId;
            await using (var stopping = new CopilotHostFactory(database, redis.ConnectionString, ai))
            {
                using var doctor = await TestData.LoginAsync(stopping, Ct);
                var visitId = await TestData.CreateVisitAsync(doctor, Ct);
                var accepted = await doctor.PostAsync(new Uri($"/api/visits/{visitId}/ai/soap-draft", UriKind.Relative), null, Ct);
                jobId = await JobClient.AcceptedIdAsync(accepted, Ct);
                await started.Task.WaitAsync(TimeSpan.FromSeconds(10), Ct);
            }

            ai.Override = null;
            await using var next = new CopilotHostFactory(database, redis.ConnectionString, ai);
            using var sameDoctor = await TestData.LoginAsync(next, Ct);
            await JobClient.UntilAsync(sameDoctor, jobId, j => j.Status == "Completed", Ct);

            await using var scope = next.Services.CreateAsyncScope();
            var audits = await scope.ServiceProvider.GetRequiredService<CopilotDbContext>().AiAuditLogs
                .AsNoTracking().OrderBy(a => a.Id).Select(a => a.ErrorCode).ToListAsync(Ct);
            Assert.Equal(["cancelled", null], audits);
        }
        finally
        {
            await postgres.DisposeAsync();
        }
    }
}

public static class TestData
{
    public static async Task<HttpClient> LoginAsync(CopilotHostFactory factory, CancellationToken cancellationToken)
    {
        var client = factory.CreateClient();
        (await client.PostAsJsonAsync(
            new Uri("/api/auth/login", UriKind.Relative),
            new { email = "doctor@hospital.local", password = "Doctor-Pass-1!" },
            cancellationToken)).EnsureSuccessStatusCode();
        return client;
    }

    public static async Task<Guid> CreateVisitAsync(HttpClient doctor, CancellationToken cancellationToken)
    {
        var patientId = await CreatedIdAsync(
            doctor,
            "/api/patients",
            new
            {
                firstName = "Zaynab",
                lastName = "Qasimi",
                dateOfBirth = "1990-03-04",
                sex = "Female",
                allergies = Array.Empty<string>(),
                chronicConditions = Array.Empty<string>(),
            },
            cancellationToken);
        return await CreatedIdAsync(doctor, "/api/visits", new { patientId, rawNotes = "raw" }, cancellationToken);
    }

    private static async Task<Guid> CreatedIdAsync(HttpClient client, string path, object body, CancellationToken cancellationToken)
    {
        var response = await client.PostAsJsonAsync(new Uri(path, UriKind.Relative), body, cancellationToken);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken)).GetProperty("id").GetGuid();
    }
}
