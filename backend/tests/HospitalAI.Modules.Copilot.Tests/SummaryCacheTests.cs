using System.Net.Http.Json;
using System.Text.Json;
using HospitalAI.Modules.Copilot.Application;
using HospitalAI.Modules.Copilot.Infrastructure;
using StackExchange.Redis;

namespace HospitalAI.Modules.Copilot.Tests;

public sealed class SummaryCacheTests : IClassFixture<CopilotFixture>
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;
    private readonly CopilotFixture _api;

    public SummaryCacheTests(CopilotFixture api)
    {
        _api = api;
        _api.Ai.Reset();
    }

    [Fact]
    public async Task A_repeated_summary_skips_the_model_and_the_queue()
    {
        var patientId = await PatientWithSignedVisitAsync();
        var first = await SummaryAsync(patientId);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _api.Ai.Override = async token =>
        {
            await release.Task.WaitAsync(token);
            return StubAiService.Json(StubAiService.DraftJson);
        };
        var blocking = await JobClient.AcceptedIdAsync(
            await _api.Doctor.PostAsync(Url($"/api/visits/{await TestData.CreateVisitAsync(_api.Doctor, Ct)}/ai/soap-draft"), null, Ct), Ct);
        await JobClient.UntilAsync(_api.Doctor, blocking, j => j.Status == "Running", Ct);

        var id = await JobClient.AcceptedIdAsync(await PostSummaryAsync(patientId), Ct);
        var again = await _api.Doctor.GetFromJsonAsync<JobView>(Url($"/api/ai/jobs/{id}"), Ct);
        release.SetResult();

        Assert.Equal("Completed", again!.Status);
        Assert.Equal(first.Result!.Value.GetRawText(), again.Result!.Value.GetRawText());
        Assert.Equal(1, SummaryCalls);
    }

    [Fact]
    public async Task Regenerating_asks_the_model_again_and_replaces_the_stored_summary()
    {
        var patientId = await PatientWithSignedVisitAsync();
        await SummaryAsync(patientId);
        _api.Ai.Override = _ => Task.FromResult(StubAiService.Json(StubAiService.SummaryJson.Replace("Known asthma.", "Newer.", StringComparison.Ordinal)));

        var fresh = await SummaryAsync(patientId, "?refresh=true");
        var stored = await SummaryAsync(patientId);

        Assert.Equal("Newer.", TextOf(fresh));
        Assert.Equal("Newer.", TextOf(stored));
        Assert.Equal(2, SummaryCalls);
    }

    [Fact]
    public async Task Signing_a_visit_makes_the_stored_summary_unusable()
    {
        var patientId = await PatientWithSignedVisitAsync();
        await SummaryAsync(patientId);

        await SignVisitAsync(patientId);
        await SummaryAsync(patientId);

        Assert.Equal(2, SummaryCalls);
        using var sent = JsonDocument.Parse(_api.Ai.Sent[^1].Body);
        Assert.Equal(2, sent.RootElement.GetProperty("visits").GetArrayLength());
    }

    [Theory]
    [InlineData("allergies")]
    [InlineData("chronicConditions")]
    [InlineData("age")]
    [InlineData("sex")]
    public async Task Changing_clinical_facts_of_the_patient_makes_the_stored_summary_unusable(string fact)
    {
        var patientId = await PatientWithSignedVisitAsync();
        await SummaryAsync(patientId);

        await UpdatePatientAsync(patientId, fact);
        await SummaryAsync(patientId);
        await SummaryAsync(patientId);

        Assert.Equal(2, SummaryCalls);
    }

    [Fact]
    public async Task Each_language_has_its_own_summary()
    {
        var patientId = await PatientWithSignedVisitAsync();
        await SummaryAsync(patientId);
        await SetLanguageAsync("ar");
        try
        {
            await SummaryAsync(patientId);
            await SummaryAsync(patientId);
        }
        finally
        {
            await SetLanguageAsync("en");
        }

        await SummaryAsync(patientId);

        Assert.Equal(2, SummaryCalls);
    }

    [Fact]
    public async Task A_different_model_does_not_reuse_the_summary()
    {
        var patientId = await PatientWithSignedVisitAsync();
        await SummaryAsync(patientId);
        await SetModelAsync("ollama", "other:1b");
        try
        {
            Assert.Equal("other:1b", (await SummaryAsync(patientId)).Result!.Value.GetProperty("model").GetString());
        }
        finally
        {
            await SetModelAsync("unsloth", "unsloth/Qwen3.5-4B-GGUF");
        }

        Assert.Equal(2, SummaryCalls);
    }

    [Fact]
    public async Task Two_waiting_requests_for_one_patient_call_the_model_once()
    {
        var patientId = await PatientWithSignedVisitAsync();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _api.Ai.Override = async token =>
        {
            await release.Task.WaitAsync(token);
            return StubAiService.Json(StubAiService.SummaryJson);
        };

        var first = await JobClient.AcceptedIdAsync(await PostSummaryAsync(patientId), Ct);
        var second = await JobClient.AcceptedIdAsync(await PostSummaryAsync(patientId), Ct);
        release.SetResult();

        foreach (var id in new[] { first, second })
        {
            Assert.Equal("Known asthma.", TextOf(await JobClient.UntilAsync(_api.Doctor, id, j => j.Status is "Completed" or "Failed", Ct)));
        }

        Assert.Equal(1, SummaryCalls);
    }

    [Fact]
    public async Task A_failed_summary_is_not_stored()
    {
        var patientId = await PatientWithSignedVisitAsync();
        _api.Ai.Override = _ => throw new HttpRequestException("refused");
        Assert.Equal("Failed", (await SummaryAsync(patientId)).Status);

        _api.Ai.Override = null;

        Assert.Equal("Known asthma.", TextOf(await SummaryAsync(patientId)));
    }

    [Fact]
    public async Task Redis_being_down_counts_as_nothing_stored()
    {
        await using var down = await ConnectionMultiplexer.ConnectAsync(
            new ConfigurationOptions { EndPoints = { "127.0.0.1:1" }, AbortOnConnectFail = false, ConnectTimeout = 200, BacklogPolicy = BacklogPolicy.FailFast });
        var cache = new RedisAiSummaryCache(down);
        var request = new AiSummaryRequest("p", "m", "en", new AiPatientContext(40, "Male", [], []), []);

        await cache.StoreAsync(Guid.NewGuid(), request, new PatientSummaryDto("S", 1, "m"));
        Assert.Null(await cache.FindAsync(Guid.NewGuid(), request));
    }

    private int SummaryCalls => _api.Ai.Sent.Count(r => r.Path == "/v1/summaries/patient-history");

    private static string? TextOf(JobView job) => job.Result!.Value.GetProperty("summary").GetString();

    private Task<HttpResponseMessage> PostSummaryAsync(Guid patientId, string query = "") =>
        _api.Doctor.PostAsync(Url($"/api/patients/{patientId}/ai/summary{query}"), null, Ct);

    private Task<JobView> SummaryAsync(Guid patientId, string query = "") =>
        JobClient.FinishedAsync(_api.Doctor, PostSummaryAsync(patientId, query), Ct);

    private async Task<Guid> PatientWithSignedVisitAsync()
    {
        var visitId = await TestData.CreateVisitAsync(_api.Doctor, Ct);
        var patientId = (await VisitAsync(visitId)).GetProperty("patientId").GetGuid();
        await SignAsync(visitId);
        return patientId;
    }

    private async Task SignVisitAsync(Guid patientId)
    {
        var created = await _api.Doctor.PostAsJsonAsync(Url("/api/visits"), new { patientId, rawNotes = "raw" }, Ct);
        created.EnsureSuccessStatusCode();
        await SignAsync((await created.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid());
    }

    private async Task SignAsync(Guid visitId)
    {
        var version = (await VisitAsync(visitId)).GetProperty("version").GetUInt32();
        (await _api.Doctor.PutAsJsonAsync(
            Url($"/api/visits/{visitId}"),
            new { version, rawNotes = "raw", subjective = "S", objective = "O", assessment = "A", plan = "P" },
            Ct)).EnsureSuccessStatusCode();
        version = (await VisitAsync(visitId)).GetProperty("version").GetUInt32();
        (await _api.Doctor.PostAsJsonAsync(Url($"/api/visits/{visitId}/sign"), new { version }, Ct)).EnsureSuccessStatusCode();
    }

    private async Task UpdatePatientAsync(Guid patientId, string fact)
    {
        var patient = await _api.Doctor.GetFromJsonAsync<JsonElement>(Url($"/api/patients/{patientId}"), Ct);
        (await _api.Doctor.PutAsJsonAsync(
            Url($"/api/patients/{patientId}"),
            new
            {
                version = patient.GetProperty("version").GetUInt32(),
                firstName = patient.GetProperty("firstName").GetString(),
                lastName = patient.GetProperty("lastName").GetString(),
                dateOfBirth = fact == "age" ? "1980-03-04" : patient.GetProperty("dateOfBirth").GetString(),
                sex = fact == "sex" ? "Male" : patient.GetProperty("sex").GetString(),
                allergies = fact == "allergies" ? new[] { "Latex" } : [],
                chronicConditions = fact == "chronicConditions" ? new[] { "Asthma" } : [],
            },
            Ct)).EnsureSuccessStatusCode();
    }

    private Task<JsonElement> VisitAsync(Guid id) => _api.Doctor.GetFromJsonAsync<JsonElement>(Url($"/api/visits/{id}"), Ct);

    private async Task SetLanguageAsync(string language) =>
        (await _api.Doctor.PutAsJsonAsync(Url("/api/auth/me/language"), new { language }, Ct)).EnsureSuccessStatusCode();

    private async Task SetModelAsync(string provider, string model) =>
        (await _api.Admin.PutAsJsonAsync(Url("/api/admin/ai/settings"), new { provider, model }, Ct)).EnsureSuccessStatusCode();

    private static Uri Url(string path) => new(path, UriKind.Relative);
}
