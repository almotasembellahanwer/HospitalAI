using System.Diagnostics;
using System.Net;
using HospitalAI.Modules.Copilot.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace HospitalAI.Modules.Copilot.Tests;

public sealed class AiReliabilityTests : IClassFixture<CopilotFixture>
{
    private const string Unavailable = """{"code":"provider_unavailable","message":"x"}""";
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;
    private readonly CopilotFixture _api;

    public AiReliabilityTests(CopilotFixture api)
    {
        _api = api;
        _api.Ai.Reset();
    }

    [Theory]
    [InlineData("unreachable")]
    [InlineData("model server down")]
    public async Task A_short_outage_is_hidden_from_the_doctor(string outage)
    {
        _api.Ai.Override = _ =>
        {
            if (_api.Ai.Sent.Count < 3)
            {
                return outage == "unreachable"
                    ? throw new HttpRequestException("refused")
                    : Task.FromResult(StubAiService.Json(Unavailable, HttpStatusCode.ServiceUnavailable));
            }

            return Task.FromResult(StubAiService.Json(StubAiService.DraftJson));
        };

        Assert.Equal("Completed", (await DraftAsync(_api.Doctor)).Status);
        Assert.Equal(3, _api.Ai.Sent.Count);
        Assert.Null((await AuditCodesAsync(_api.Factory))[^1]);
    }

    [Theory]
    [InlineData("timeout")]
    [InlineData("invalid model output")]
    public async Task A_slow_or_wrong_answer_is_not_asked_for_again(string failure)
    {
        _api.Ai.Override = _ => failure == "timeout"
            ? throw new TaskCanceledException("timed out")
            : Task.FromResult(StubAiService.Json("""{"code":"invalid_model_output","message":"x"}""", HttpStatusCode.BadGateway));

        Assert.Equal("Failed", (await DraftAsync(_api.Doctor)).Status);
        Assert.Single(_api.Ai.Sent);
    }

    [Fact]
    public async Task A_long_outage_stops_the_calls_until_the_break_ends()
    {
        using var ai = new StubAiService();
        ai.Override = _ => throw new HttpRequestException("refused");
        await using var host = await _api.SeparateHostAsync(ai, circuitMinimumCalls: 3);
        using var doctor = await TestData.LoginAsync(host, Ct);

        await DraftAsync(doctor);
        Assert.Equal(3, ai.Sent.Count);
        var blocked = await DraftAsync(doctor);
        Assert.Equal(("Failed", "ai_unavailable"), (blocked.Status, blocked.ErrorCode));
        Assert.Equal(3, ai.Sent.Count);

        ai.Override = null;
        await Task.Delay(TimeSpan.FromSeconds(1.2), Ct);
        Assert.Equal("Completed", (await DraftAsync(doctor)).Status);
        Assert.Equal(["unreachable", "circuit_open", null], await AuditCodesAsync(host));
    }

    [Fact]
    public async Task The_background_job_belongs_to_the_trace_of_the_request_that_started_it()
    {
        var jobs = new List<Activity>();
        using var listener = new ActivityListener
        {
            ShouldListenTo = source => source.Name == "HospitalAI.Copilot",
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
            ActivityStopped = activity =>
            {
                lock (jobs)
                {
                    jobs.Add(activity);
                }
            },
        };
        ActivitySource.AddActivityListener(listener);
        var trace = ActivityTraceId.CreateRandom();
        var visitId = await TestData.CreateVisitAsync(_api.Doctor, Ct);
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/visits/{visitId}/ai/soap-draft");
        request.Headers.Add("traceparent", $"00-{trace}-{ActivitySpanId.CreateRandom()}-01");

        var id = await JobClient.AcceptedIdAsync(await _api.Doctor.SendAsync(request, Ct), Ct);
        await JobClient.UntilAsync(_api.Doctor, id, job => job.Status == "Completed", Ct);

        Activity? job = null;
        for (var i = 0; i < 100 && job is null; i++)
        {
            await Task.Delay(20, Ct);
            lock (jobs)
            {
                job = jobs.SingleOrDefault(a => a.TraceId == trace);
            }
        }

        Assert.NotNull(job);
        Assert.Equal("SoapDraft", job.GetTagItem("ai.operation"));
        Assert.Equal("Completed", job.GetTagItem("ai.outcome"));
        Assert.Equal(id, job.GetTagItem("ai.job.id"));
    }

    private static async Task<JobView> DraftAsync(HttpClient doctor)
    {
        var visitId = await TestData.CreateVisitAsync(doctor, Ct);
        return await JobClient.FinishedAsync(
            doctor, doctor.PostAsync(new Uri($"/api/visits/{visitId}/ai/soap-draft", UriKind.Relative), null, Ct), Ct);
    }

    private static async Task<List<string?>> AuditCodesAsync(CopilotHostFactory host)
    {
        await using var scope = host.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<CopilotDbContext>().AiAuditLogs
            .AsNoTracking().OrderBy(a => a.Id).Select(a => a.ErrorCode).ToListAsync(Ct);
    }
}
