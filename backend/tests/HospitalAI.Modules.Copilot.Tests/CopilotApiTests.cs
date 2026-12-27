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

        var response = await DraftAsync(visitId);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var draft = await response.Content.ReadFromJsonAsync<Draft>(Ct);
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

        await DraftAsync(visitId);
        await SummaryAsync(patientId);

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
            await DraftAsync(visitId);
        }
        finally
        {
            await SetLanguageAsync("en");
        }

        await DraftAsync(visitId);

        Assert.Contains("\"language\":\"ar\"", _api.Ai.Sent[0].Body, StringComparison.Ordinal);
        Assert.Contains("\"language\":\"en\"", _api.Ai.Sent[1].Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_patient_without_signed_visits_gets_no_summary_and_no_ai_call()
    {
        var patientId = await CreatePatientAsync();
        await CreateVisitAsync(patientId, "a draft does not count");

        var response = await SummaryAsync(patientId);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(new Summary(null, 0, null), await response.Content.ReadFromJsonAsync<Summary>(Ct));
        Assert.Empty(_api.Ai.Sent);
        Assert.Empty(await AuditAsync(patientId));
    }

    [Fact]
    public async Task A_summary_reports_how_many_visits_it_used()
    {
        var patientId = await CreatePatientAsync();
        await SignVisitAsync(patientId);

        var summary = await (await SummaryAsync(patientId)).Content.ReadFromJsonAsync<Summary>(Ct);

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
    public async Task Any_ai_failure_is_503_ai_unavailable_and_audited_with_its_reason(string failure, string auditedCode)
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

        var response = await DraftAsync(visitId);

        await AssertProblemAsync(response, HttpStatusCode.ServiceUnavailable, "ai_unavailable");
        var audit = Assert.Single(await AuditAsync(patientId));
        Assert.False(audit.Success);
        Assert.Equal(auditedCode, audit.ErrorCode);
        Assert.Equal(HttpStatusCode.OK, (await _api.Doctor.GetAsync(Url($"/api/visits/{visitId}"), Ct)).StatusCode);
    }

    [Fact]
    public async Task A_call_the_doctor_abandons_is_still_audited()
    {
        var patientId = await CreatePatientAsync();
        var visitId = await CreateVisitAsync(patientId, "raw");
        var started = new TaskCompletionSource();
        _api.Ai.Override = async token =>
        {
            started.SetResult();
            await Task.Delay(Timeout.Infinite, token);
            return new HttpResponseMessage();
        };
        using var abort = CancellationTokenSource.CreateLinkedTokenSource(Ct);

        var call = _api.Doctor.PostAsync(Url($"/api/visits/{visitId}/ai/soap-draft"), null, abort.Token);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(10), Ct);
        await abort.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => call);

        var audits = await AuditAsync(patientId);
        for (var i = 0; i < 50 && audits.Count == 0; i++)
        {
            await Task.Delay(100, Ct);
            audits = await AuditAsync(patientId);
        }

        Assert.Equal("cancelled", Assert.Single(audits).ErrorCode);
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
            await DraftAsync(visitId);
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
