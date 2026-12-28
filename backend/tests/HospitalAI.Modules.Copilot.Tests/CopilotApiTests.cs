using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HospitalAI.Modules.Copilot.Domain;
using HospitalAI.Modules.Copilot.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace HospitalAI.Modules.Copilot.Tests;

public sealed class CopilotApiTests : IClassFixture<CopilotFixture>
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;
    private readonly CopilotFixture _api;

    public CopilotApiTests(CopilotFixture api)
    {
        _api = api;
        _api.Ai.Reset();
    }

    [Fact]
    public async Task A_soap_draft_is_returned_audited_and_not_saved()
    {
        var patientId = await CreatePatientAsync();
        var visitId = await CreateVisitAsync(patientId, "cough 3 days");

        var draft = await ResultAsync<Draft>(DraftAsync(visitId));

        Assert.Equal(new Draft("S", "O", "A", "P", "unsloth/Qwen3.5-4B-GGUF"), draft);
        var visit = await GetVisitAsync(visitId);
        Assert.Equal(string.Empty, visit.GetProperty("subjective").GetString());
        Assert.False(visit.GetProperty("aiDrafted").GetBoolean());
        var audit = Assert.Single(await AuditAsync(patientId));
        Assert.True(audit.Success);
        Assert.Null(audit.ErrorCode);
        Assert.Equal(AiOperation.SoapDraft, audit.Operation);
        Assert.Equal(("unsloth", "unsloth/Qwen3.5-4B-GGUF"), (audit.Provider, audit.Model));
    }

    [Fact]
    public async Task Requests_carry_the_context_and_key_but_no_direct_identifier()
    {
        var patientId = await CreatePatientAsync();
        await SignVisitAsync(patientId);
        var visitId = await CreateVisitAsync(patientId, "cough 3 days");
        var mrn = (await _api.Doctor.GetFromJsonAsync<JsonElement>(Url($"/api/patients/{patientId}"), Ct)).GetProperty("mrn").GetString()!;

        await FinishedAsync(DraftAsync(visitId));
        await FinishedAsync(SummaryAsync(patientId));

        Assert.Equal(["/v1/notes/soap-draft", "/v1/summaries/patient-history"], _api.Ai.Sent.Select(r => r.Path));
        foreach (var request in _api.Ai.Sent)
        {
            Assert.Equal("test-key", request.ApiKey);
            foreach (var identifier in new[] { "Zaynab", "Qasimi", mrn, "+962 7 9000", "1990-03-04", patientId.ToString() })
            {
                Assert.DoesNotContain(identifier, request.Body, StringComparison.OrdinalIgnoreCase);
            }

            using var body = JsonDocument.Parse(request.Body);
            var patient = body.RootElement.GetProperty("patient");
            Assert.Equal(["ageYears", "allergies", "chronicConditions", "sex"], patient.EnumerateObject().Select(p => p.Name).Order());
            Assert.Equal(36, patient.GetProperty("ageYears").GetInt32());
            Assert.Equal("penicillin", patient.GetProperty("allergies")[0].GetString());
        }

        using var summary = JsonDocument.Parse(_api.Ai.Sent[1].Body);
        Assert.Equal(["language", "model", "patient", "provider", "visits"], summary.RootElement.EnumerateObject().Select(p => p.Name).Order());
        var visit = Assert.Single(summary.RootElement.GetProperty("visits").EnumerateArray());
        Assert.Equal("2026-06-15", visit.GetProperty("date").GetString());
    }

    [Fact]
    public async Task Output_language_follows_the_users_preference()
    {
        var visitId = await CreateVisitAsync(await CreatePatientAsync(), "raw");

        await SetLanguageAsync("ar");
        try
        {
            await FinishedAsync(DraftAsync(visitId));
        }
        finally
        {
            await SetLanguageAsync("en");
        }

        await FinishedAsync(DraftAsync(visitId));

        Assert.Contains("\"language\":\"ar\"", _api.Ai.Sent[0].Body, StringComparison.Ordinal);
        Assert.Contains("\"language\":\"en\"", _api.Ai.Sent[1].Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_patient_without_signed_visits_gets_no_summary_and_no_ai_call()
    {
        var patientId = await CreatePatientAsync();
        await CreateVisitAsync(patientId, "a draft does not count");

        Assert.Equal(new Summary(null, 0, null), await ResultAsync<Summary>(SummaryAsync(patientId)));
        Assert.Empty(_api.Ai.Sent);
        Assert.Empty(await AuditAsync(patientId));
    }

    [Fact]
    public async Task A_summary_reports_how_many_visits_it_used()
    {
        var patientId = await CreatePatientAsync();
        await SignVisitAsync(patientId);

        var summary = await ResultAsync<Summary>(SummaryAsync(patientId));

        Assert.Equal(new Summary("Known asthma.", 1, "unsloth/Qwen3.5-4B-GGUF"), summary);
        Assert.Equal(AiOperation.Summary, Assert.Single(await AuditAsync(patientId)).Operation);
    }

    public static TheoryData<string, string> Failures() => new()
    {
        { "unreachable", "unreachable" },
        { "timeout", "timeout" },
        { "not_json", "invalid_response" },
        { "missing_field", "invalid_response" },
        { "null_field", "invalid_response" },
        { "service_error", "provider_unavailable" },
        { "plain_500", "http_500" },
    };

    [Theory]
    [MemberData(nameof(Failures))]
    public async Task Any_ai_failure_fails_the_job_and_is_audited_with_its_reason(string failure, string auditedCode)
    {
        var patientId = await CreatePatientAsync();
        var visitId = await CreateVisitAsync(patientId, "raw");
        _api.Ai.Override = _ => failure switch
        {
            "unreachable" => throw new HttpRequestException("refused"),
            "timeout" => throw new TaskCanceledException("timed out"),
            "not_json" => Task.FromResult(StubAiService.Json("oops")),
            "missing_field" => Task.FromResult(StubAiService.Json("""{"subjective":"S"}""")),
            "null_field" => Task.FromResult(StubAiService.Json("""{"subjective":"S","objective":"O","assessment":"A","plan":null}""")),
            "service_error" => Task.FromResult(StubAiService.Json("""{"code":"provider_unavailable","message":"x"}""", HttpStatusCode.ServiceUnavailable)),
            _ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError)),
        };

        var job = await FinishedAsync(DraftAsync(visitId));

        Assert.Equal(("Failed", "ai_unavailable"), (job.Status, job.ErrorCode));
        Assert.Null(job.Result);
        var audit = Assert.Single(await AuditAsync(patientId));
        Assert.False(audit.Success);
        Assert.Equal(auditedCode, audit.ErrorCode);
        Assert.Equal(HttpStatusCode.OK, (await _api.Doctor.GetAsync(Url($"/api/visits/{visitId}"), Ct)).StatusCode);
    }

    [Fact]
    public async Task Drafting_needs_raw_notes_and_an_unsigned_visit()
    {
        var patientId = await CreatePatientAsync();

        await AssertProblemAsync(await DraftAsync(await CreateVisitAsync(patientId, "  ")), HttpStatusCode.BadRequest, "copilot.no_raw_notes");
        await AssertProblemAsync(await DraftAsync(await SignVisitAsync(patientId)), HttpStatusCode.Conflict, "visits.already_signed");
        Assert.Equal(HttpStatusCode.NotFound, (await DraftAsync(Guid.NewGuid())).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SummaryAsync(Guid.NewGuid())).StatusCode);
        Assert.Empty(_api.Ai.Sent);
    }

    [Fact]
    public async Task Switching_the_model_applies_to_the_next_call()
    {
        var patientId = await CreatePatientAsync();
        var visitId = await CreateVisitAsync(patientId, "raw");

        Assert.Equal(HttpStatusCode.NoContent, (await PutSettingsAsync("ollama", "other:1b")).StatusCode);
        try
        {
            await FinishedAsync(DraftAsync(visitId));
            var settings = await _api.Admin.GetFromJsonAsync<JsonElement>(Url("/api/admin/ai/settings"), Ct);
            Assert.Equal("other:1b", settings.GetProperty("model").GetString());
            Assert.NotEqual(JsonValueKind.Null, settings.GetProperty("updatedById").ValueKind);
        }
        finally
        {
            await PutSettingsAsync("unsloth", "unsloth/Qwen3.5-4B-GGUF");
        }

        var audit = Assert.Single(await AuditAsync(patientId));
        Assert.Equal(("ollama", "other:1b"), (audit.Provider, audit.Model));
    }

    [Fact]
    public async Task Saves_at_once_store_the_provider_and_model_of_one_of_them()
    {
        (string Provider, string Model)[] choices = [("unsloth", "unsloth/Qwen3.5-4B-GGUF"), ("ollama", "other:1b")];
        try
        {
            for (var round = 0; round < 20; round++)
            {
                _api.Ai.Override = null;
                Assert.Equal(HttpStatusCode.NoContent, (await PutSettingsAsync("ollama", "qwen2.5:7b")).StatusCode);

                var arrived = 0;
                var both = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                _api.Ai.Override = async cancellationToken =>
                {
                    if (Interlocked.Increment(ref arrived) == choices.Length)
                    {
                        both.SetResult();
                    }

                    await both.Task.WaitAsync(cancellationToken);
                    return StubAiService.Json(StubAiService.ProvidersJson);
                };

                var saves = await Task.WhenAll(choices.Select(c => PutSettingsAsync(c.Provider, c.Model)));

                Assert.All(saves, save => Assert.Equal(HttpStatusCode.NoContent, save.StatusCode));
                var settings = await _api.Admin.GetFromJsonAsync<JsonElement>(Url("/api/admin/ai/settings"), Ct);
                Assert.Contains((settings.GetProperty("provider").GetString()!, settings.GetProperty("model").GetString()!), choices);
            }
        }
        finally
        {
            _api.Ai.Override = null;
            await PutSettingsAsync("unsloth", "unsloth/Qwen3.5-4B-GGUF");
        }
    }

    [Theory]
    [InlineData("ollama", "not-installed", HttpStatusCode.BadRequest)]
    [InlineData("ollama", "unsloth/Qwen3.5-4B-GGUF", HttpStatusCode.BadRequest)]
    [InlineData("claude", "qwen2.5:7b", HttpStatusCode.BadRequest)]
    [InlineData("", "", HttpStatusCode.BadRequest)]
    [InlineData(null, null, HttpStatusCode.BadRequest)]
    public async Task Models_that_are_not_installed_are_rejected(string? provider, string? model, HttpStatusCode expected)
    {
        Assert.Equal(expected, (await PutSettingsAsync(provider, model)).StatusCode);

        var settings = await _api.Admin.GetFromJsonAsync<JsonElement>(Url("/api/admin/ai/settings"), Ct);
        Assert.Equal("unsloth/Qwen3.5-4B-GGUF", settings.GetProperty("model").GetString());
    }

    [Fact]
    public async Task Settings_cannot_be_checked_while_the_provider_is_down()
    {
        _api.Ai.Override = _ => Task.FromResult(StubAiService.Json("""[{"provider":"unsloth","available":false,"models":[]}]"""));
        await AssertProblemAsync(await PutSettingsAsync("unsloth", "unsloth/Qwen3.5-4B-GGUF"), HttpStatusCode.ServiceUnavailable, "ai_unavailable");

        _api.Ai.Override = _ => throw new HttpRequestException("refused");
        await AssertProblemAsync(await _api.Admin.GetAsync(Url("/api/admin/ai/providers"), Ct), HttpStatusCode.ServiceUnavailable, "ai_unavailable");
    }

    [Fact]
    public async Task Doctors_use_the_copilot_and_admins_configure_it()
    {
        var id = Guid.NewGuid();
        foreach (var (client, expected) in new[] { (_api.Anonymous, HttpStatusCode.Unauthorized), (_api.Admin, HttpStatusCode.Forbidden) })
        {
            Assert.Equal(expected, (await client.GetAsync(Url($"/api/ai/jobs/{id}"), Ct)).StatusCode);
            Assert.Equal(expected, (await client.GetAsync(Url($"/api/ai/jobs/{id}/events"), Ct)).StatusCode);
            Assert.Equal(expected, (await client.PostAsync(Url($"/api/visits/{id}/ai/soap-draft"), null, Ct)).StatusCode);
            Assert.Equal(expected, (await client.PostAsync(Url($"/api/patients/{id}/ai/summary"), null, Ct)).StatusCode);
        }

        foreach (var (client, expected) in new[] { (_api.Anonymous, HttpStatusCode.Unauthorized), (_api.Doctor, HttpStatusCode.Forbidden) })
        {
            Assert.Equal(expected, (await client.GetAsync(Url("/api/admin/ai/providers"), Ct)).StatusCode);
            Assert.Equal(expected, (await client.GetAsync(Url("/api/admin/ai/settings"), Ct)).StatusCode);
            Assert.Equal(expected, (await client.PutAsJsonAsync(Url("/api/admin/ai/settings"), new { }, Ct)).StatusCode);
        }
    }

    private async Task<Guid> CreatePatientAsync() => await CreatedIdAsync(_api.Doctor.PostAsJsonAsync(
        Url("/api/patients"),
        new
        {
            firstName = "Zaynab",
            lastName = "Qasimi",
            dateOfBirth = "1990-03-04",
            sex = "Female",
            phone = "+962 7 9000",
            allergies = new[] { "penicillin" },
            chronicConditions = new[] { "asthma" },
        },
        Ct));

    private async Task<Guid> CreateVisitAsync(Guid patientId, string rawNotes) =>
        await CreatedIdAsync(_api.Doctor.PostAsJsonAsync(Url("/api/visits"), new { patientId, rawNotes }, Ct));

    private async Task<Guid> SignVisitAsync(Guid patientId)
    {
        var id = await CreateVisitAsync(patientId, "raw");
        var version = (await GetVisitAsync(id)).GetProperty("version").GetUInt32();
        (await _api.Doctor.PutAsJsonAsync(
            Url($"/api/visits/{id}"),
            new { version, rawNotes = "raw", subjective = "S", objective = "O", assessment = "A", plan = "P" },
            Ct)).EnsureSuccessStatusCode();
        version = (await GetVisitAsync(id)).GetProperty("version").GetUInt32();
        (await _api.Doctor.PostAsJsonAsync(Url($"/api/visits/{id}/sign"), new { version }, Ct)).EnsureSuccessStatusCode();
        return id;
    }

    private Task<JsonElement> GetVisitAsync(Guid id) => _api.Doctor.GetFromJsonAsync<JsonElement>(Url($"/api/visits/{id}"), Ct);

    private Task<HttpResponseMessage> DraftAsync(Guid visitId) =>
        _api.Doctor.PostAsync(Url($"/api/visits/{visitId}/ai/soap-draft"), null, Ct);

    private Task<HttpResponseMessage> SummaryAsync(Guid patientId) =>
        _api.Doctor.PostAsync(Url($"/api/patients/{patientId}/ai/summary"), null, Ct);

    private Task<JobView> FinishedAsync(Task<HttpResponseMessage> accepted) => JobClient.FinishedAsync(_api.Doctor, accepted, Ct);

    private async Task<T?> ResultAsync<T>(Task<HttpResponseMessage> accepted)
    {
        var job = await FinishedAsync(accepted);
        Assert.Equal("Completed", job.Status);
        return job.Result!.Value.Deserialize<T>(JsonSerializerOptions.Web);
    }

    private Task<HttpResponseMessage> PutSettingsAsync(string? provider, string? model) =>
        _api.Admin.PutAsJsonAsync(Url("/api/admin/ai/settings"), new { provider, model }, Ct);

    private async Task SetLanguageAsync(string language) =>
        (await _api.Doctor.PutAsJsonAsync(Url("/api/auth/me/language"), new { language }, Ct)).EnsureSuccessStatusCode();

    private async Task<List<AiAuditLog>> AuditAsync(Guid patientId)
    {
        await using var scope = _api.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<CopilotDbContext>();
        return await db.AiAuditLogs.AsNoTracking().Where(a => a.PatientId == patientId).ToListAsync(Ct);
    }

    private static async Task<Guid> CreatedIdAsync(Task<HttpResponseMessage> call)
    {
        var response = await call;
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid();
    }

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode expected, string code)
    {
        Assert.Equal(expected, response.StatusCode);
        Assert.Equal(code, (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString());
    }

    private static Uri Url(string path) => new(path, UriKind.Relative);

    private sealed record Draft(string Subjective, string Objective, string Assessment, string Plan, string Model);

    private sealed record Summary([property: System.Text.Json.Serialization.JsonPropertyName("summary")] string? Text, int VisitsUsed, string? Model);
}
