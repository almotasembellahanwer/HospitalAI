using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Net.ServerSentEvents;
using System.Text.Json;
using HospitalAI.Modules.Copilot.Application;
using HospitalAI.Modules.Copilot.Domain;
using HospitalAI.Modules.Copilot.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OpenTelemetry;
using OpenTelemetry.Trace;

namespace HospitalAI.Modules.Copilot.Tests;

public sealed class QuestionApiTests : IClassFixture<CopilotFixture>
{
    private const string EmbeddingsPath = "/v1/embeddings";
    private const string AnswerPath = "/v1/answers/patient-question";
    private const string Question = "When was the dose changed?";
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;
    private readonly CopilotFixture _api;

    public QuestionApiTests(CopilotFixture api)
    {
        _api = api;
        _api.Ai.Reset();
    }

    [Fact]
    public async Task A_question_is_answered_from_the_signed_visits_with_its_sources()
    {
        var patientId = await CreatePatientAsync();
        var assessment = "Asthma stable.\n\u0627\u0644\u0631\u0628\u0648 \u0645\u0633\u062a\u0642\u0631.";
        var visitId = await SignVisitAsync(patientId, new Note("Cough.", "Wheeze.", assessment, "Raise the dose."));
        _api.Ai.VectorFor = text => text == Question || text.StartsWith("Asthma", StringComparison.Ordinal)
            ? StubAiService.Vector(1)
            : StubAiService.Vector(1, 1);
        Answers("Stable [3], dose raised [1]. Still stable [3].");

        var job = await FinishedAsync(AskAsync(patientId, $"  {Question}  "));

        Assert.Equal(("Question", "Completed"), (job.Operation, job.Status));
        var result = Result(job);
        Assert.Equal("Stable [3], dose raised [1]. Still stable [3].", result.Text);
        Assert.Equal(1, result.VisitsSearched);
        Assert.Equal("unsloth/Qwen3.5-4B-GGUF", result.Model);
        Assert.Equal([1, 3], result.Sources.Select(s => s.Number));
        Assert.Equal(new Source(1, visitId, "2026-06-15", "Assessment", assessment), result.Sources[0]);
        Assert.DoesNotContain(Question, job.Result!.Value.GetRawText(), StringComparison.Ordinal);

        Assert.Equal([EmbeddingsPath, EmbeddingsPath, AnswerPath], _api.Ai.Sent.Select(r => r.Path));
        using var body = JsonDocument.Parse(_api.Ai.Sent[^1].Body);
        var root = body.RootElement;
        Assert.Equal(
            ["language", "model", "passages", "patient", "provider", "question"],
            root.EnumerateObject().Select(p => p.Name).Order());
        Assert.Equal(Question, root.GetProperty("question").GetString());
        Assert.Equal([1, 2, 3, 4], root.GetProperty("passages").EnumerateArray().Select(p => p.GetProperty("number").GetInt32()));

        var audit = Assert.Single(await AuditAsync(patientId));
        Assert.True(audit.Success);
        Assert.Equal(AiOperation.Question, audit.Operation);
        Assert.Equal(("unsloth", "unsloth/Qwen3.5-4B-GGUF"), (audit.Provider, audit.Model));
    }

    [Fact]
    public async Task A_patient_without_signed_visits_is_answered_at_once_without_an_ai_call()
    {
        var patientId = await CreatePatientAsync();
        await CreateVisitAsync(patientId);

        var id = await JobClient.AcceptedIdAsync(await AskAsync(patientId, Question), Ct);

        var job = await _api.Doctor.GetFromJsonAsync<JobView>(Url($"/api/ai/jobs/{id}"), Ct);
        Assert.Equal(("Question", "Completed"), (job!.Operation, job.Status));
        var result = Result(job);
        Assert.Equal((null, 0, null), (result.Text, result.VisitsSearched, result.Model));
        Assert.Empty(result.Sources);
        await using var stream = await _api.Doctor.GetStreamAsync(Url($"/api/ai/jobs/{id}/events"), Ct);
        var events = new List<string>();
        await foreach (var item in SseParser.Create(stream).EnumerateAsync(Ct))
        {
            events.Add(item.Data);
        }

        Assert.Contains("\"Completed\"", Assert.Single(events), StringComparison.Ordinal);
        Assert.Empty(_api.Ai.Sent);
        Assert.Empty(await AuditAsync(patientId));
    }

    [Theory]
    [InlineData("{}", HttpStatusCode.BadRequest)]
    [InlineData("""{"question":null}""", HttpStatusCode.BadRequest)]
    [InlineData("""{"question":""}""", HttpStatusCode.BadRequest)]
    [InlineData("""{"question":"   \n "}""", HttpStatusCode.BadRequest)]
    public async Task A_missing_or_blank_question_is_refused_even_for_an_unknown_patient(string json, HttpStatusCode expected)
    {
        foreach (var patientId in new[] { await CreatePatientAsync(), Guid.NewGuid() })
        {
            using var content = new StringContent(json, System.Text.Encoding.UTF8, "application/json");

            var response = await _api.Doctor.PostAsync(Url($"/api/patients/{patientId}/ai/questions"), content, Ct);

            Assert.Equal(expected, response.StatusCode);
        }
    }

    [Fact]
    public async Task A_question_is_limited_to_500_characters_and_needs_a_known_patient()
    {
        var patientId = await CreatePatientAsync();

        Assert.Equal(HttpStatusCode.Accepted, (await AskAsync(patientId, "a")).StatusCode);
        Assert.Equal(HttpStatusCode.Accepted, (await AskAsync(patientId, $"  {new string('a', 500)}  ")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await AskAsync(patientId, new string('a', 501))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await AskAsync(patientId, Question, new string('k', 101))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await AskAsync(Guid.NewGuid(), Question)).StatusCode);
    }

    [Fact]
    public async Task Only_a_doctor_can_ask()
    {
        var url = Url($"/api/patients/{Guid.NewGuid()}/ai/questions");

        Assert.Equal(HttpStatusCode.Unauthorized, (await _api.Anonymous.PostAsJsonAsync(url, new { question = Question }, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await _api.Admin.PostAsJsonAsync(url, new { question = Question }, Ct)).StatusCode);
    }

    [Fact]
    public async Task A_key_gives_one_job_for_one_question_about_one_patient()
    {
        var patientId = await SignedPatientAsync();
        var key = Guid.NewGuid().ToString();

        var responses = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => AskAsync(patientId, Question, key)));

        var ids = new HashSet<Guid>();
        foreach (var response in responses)
        {
            ids.Add(await JobClient.AcceptedIdAsync(response, Ct));
        }

        var id = Assert.Single(ids);
        Assert.Equal(id, await JobClient.AcceptedIdAsync(await AskAsync(patientId, $" {Question} ", key), Ct));
        await JobClient.UntilAsync(_api.Doctor, id, job => job.Status == "Completed", Ct);
        Assert.Single(await AuditAsync(patientId));
        await AssertKeyReusedAsync(await AskAsync(patientId, "Another question?", key));
        await AssertKeyReusedAsync(await AskAsync(await CreatePatientAsync(), Question, key));
        await AssertKeyReusedAsync(await PostAsync($"/api/patients/{patientId}/ai/summary", null, key));
    }

    [Fact]
    public async Task Another_patients_visits_and_drafts_are_never_sent_even_when_closest()
    {
        var other = await CreatePatientAsync();
        await SignVisitAsync(other, Note.Of("Foreign"));
        await CreateDraftAsync(other, Note.Of("Otherdraft"));
        var patientId = await CreatePatientAsync();
        await SignVisitAsync(patientId, Note.Of("Own"));
        await CreateDraftAsync(patientId, Note.Of("Owndraft"));
        _api.Ai.VectorFor = text =>
            text.StartsWith("Own ", StringComparison.Ordinal) ? StubAiService.Vector(1, 1) : StubAiService.Vector(1);
        await FinishedAsync(AskAsync(other, Question));
        _api.Ai.Sent.Clear();
        Answers("Found [1] [2] [3] [4].");

        var job = await FinishedAsync(AskAsync(patientId, Question));

        Assert.All(Result(job).Sources, s => Assert.StartsWith("Own ", s.Text, StringComparison.Ordinal));
        Assert.All(_api.Ai.Sent, r =>
        {
            Assert.DoesNotContain("Foreign", r.Body, StringComparison.Ordinal);
            Assert.DoesNotContain("draft", r.Body, StringComparison.Ordinal);
        });
        Assert.Equal(1, Result(job).VisitsSearched);
    }

    [Fact]
    public async Task An_old_visit_is_found_and_the_newest_assessment_and_plan_are_always_sent()
    {
        var patientId = await CreatePatientAsync();
        var oldest = await SignVisitAsync(patientId, new Note("Needle one", "Needle two", "Needle three", "Needle four"));
        for (var i = 0; i < 20; i++)
        {
            await SignVisitAsync(patientId, Note.Of($"Filler{i}"));
        }

        var newest = await SignVisitAsync(patientId, Note.Of("Latest"));
        _api.Ai.VectorFor = text => text == Question || text.StartsWith("Needle", StringComparison.Ordinal)
            ? StubAiService.Vector(1)
            : StubAiService.Vector(text.StartsWith("Latest", StringComparison.Ordinal) ? -1 : 0, 1);
        Answers("Found [1].");

        var job = await FinishedAsync(AskAsync(patientId, Question));

        Assert.Equal(22, Result(job).VisitsSearched);
        var passages = SentPassages();
        Assert.Equal(10, passages.Count);
        Assert.Equal(10, passages.Select(p => p.Text).Distinct().Count());
        Assert.Contains("Latest Assessment", passages.Select(p => p.Text));
        Assert.Contains("Latest Plan", passages.Select(p => p.Text));
        Assert.Equal(4, passages.Count(p => p.Text.StartsWith("Needle", StringComparison.Ordinal)));
        Assert.Equal(oldest, Assert.Single(Result(job).Sources).VisitId);
        Assert.NotEqual(oldest, newest);
    }

    [Fact]
    public async Task A_newest_visit_among_the_closest_is_not_sent_twice()
    {
        var patientId = await CreatePatientAsync();
        await SignVisitAsync(patientId, Note.Of("Only"));

        await FinishedAsync(AskAsync(patientId, Question));

        Assert.Equal(
            ["Only Assessment", "Only Objective", "Only Plan", "Only Subjective"],
            SentPassages().Select(p => p.Text).Order());
    }

    [Fact]
    public async Task Only_unindexed_visits_are_embedded_and_a_new_one_is_found_next_time()
    {
        var patientId = await SignedPatientAsync();
        await FinishedAsync(AskAsync(patientId, Question));
        _api.Ai.Sent.Clear();

        await FinishedAsync(AskAsync(patientId, Question));

        Assert.Equal([EmbeddingsPath, AnswerPath], _api.Ai.Sent.Select(r => r.Path));
        Assert.Equal([Question], Texts(_api.Ai.Sent[0]));

        await SignVisitAsync(patientId, Note.Of("Fresh"));
        _api.Ai.Sent.Clear();

        var job = await FinishedAsync(AskAsync(patientId, Question));

        Assert.Equal(2, Result(job).VisitsSearched);
        Assert.Equal([4, 1], _api.Ai.Sent.Where(r => r.Path == EmbeddingsPath).Select(r => Texts(r).Length));
        Assert.Contains("Fresh Plan", SentPassages().Select(p => p.Text));
    }

    [Fact]
    public async Task Visits_indexed_with_another_embedding_model_are_indexed_again()
    {
        var patientId = await CreatePatientAsync();
        var visitId = await SignVisitAsync(patientId, Note.Of("Seen"));
        await using (var scope = _api.Factory.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<IPassageIndex>().SaveVisitAsync(
                patientId, visitId, "old-model", [new EmbeddedPassage(VisitSection.Plan, 0, 4, StubAiService.Vector(1))], Ct);
        }

        await FinishedAsync(AskAsync(patientId, Question));

        Assert.Equal([4, 1], _api.Ai.Sent.Where(r => r.Path == EmbeddingsPath).Select(r => Texts(r).Length));
        Assert.Equal(4, SentPassages().Count);
    }

    [Fact]
    public async Task Two_questions_at_once_index_a_visit_once()
    {
        var patientId = await SignedPatientAsync();

        var jobs = await Task.WhenAll(
            FinishedAsync(AskAsync(patientId, Question)), FinishedAsync(AskAsync(patientId, Question)));

        Assert.All(jobs, job => Assert.Equal("Completed", job.Status));
        Assert.Equal(4, SentPassages().Count);
        Assert.Equal(2, (await AuditAsync(patientId)).Count);
    }

    [Fact]
    public async Task An_answer_not_found_in_the_visits_has_no_sources()
    {
        var patientId = await SignedPatientAsync();
        Reply("""{"answered":false,"answer":null,"provider":"unsloth","model":"m","latencyMs":5}""");

        var job = await FinishedAsync(AskAsync(patientId, Question));

        var result = Result(job);
        Assert.Equal((null, 1, "unsloth/Qwen3.5-4B-GGUF"), (result.Text, result.VisitsSearched, result.Model));
        Assert.Empty(result.Sources);
        Assert.True(Assert.Single(await AuditAsync(patientId)).Success);
    }

    public static TheoryData<string, string, string> Failures() => new()
    {
        { EmbeddingsPath, """{"code":"provider_unavailable","message":"x"}""", "provider_unavailable" },
        { EmbeddingsPath, """{"model":"bge-m3","vectors":[]}""", "invalid_response" },
        { EmbeddingsPath, """{"model":"bge-m3"}""", "invalid_response" },
        { EmbeddingsPath, """{"model":"other","vectors":[]}""", "invalid_response" },
        { AnswerPath, """{"code":"invalid_model_output","message":"x"}""", "invalid_model_output" },
        { AnswerPath, """{"answered":true,"answer":"See [99].","provider":"u","model":"m","latencyMs":5}""", "invalid_response" },
        { AnswerPath, """{"answered":true,"answer":"See [1] and [99999999999].","provider":"u","model":"m","latencyMs":5}""", "invalid_response" },
        { AnswerPath, """{"answered":true,"answer":"No marker.","provider":"u","model":"m","latencyMs":5}""", "invalid_response" },
        { AnswerPath, """{"answered":true,"answer":null,"provider":"u","model":"m","latencyMs":5}""", "invalid_response" },
        { AnswerPath, """{"answer":"See [1]."}""", "invalid_response" },
    };

    [Theory]
    [MemberData(nameof(Failures))]
    public async Task A_failure_in_any_step_fails_the_job_with_one_audit_row_and_a_retry_works(
        string path, string reply, string auditedCode)
    {
        var patientId = await SignedPatientAsync();
        var status = reply.Contains("\"code\"", StringComparison.Ordinal) ? HttpStatusCode.ServiceUnavailable : HttpStatusCode.OK;
        _api.Ai.Respond = request => request.Path == path ? StubAiService.Json(reply, status) : null;

        var failed = await FinishedAsync(AskAsync(patientId, Question));

        Assert.Equal(("Failed", "ai_unavailable"), (failed.Status, failed.ErrorCode));
        Assert.Null(failed.Result);
        var audit = Assert.Single(await AuditAsync(patientId));
        Assert.Equal((false, auditedCode, AiOperation.Question), (audit.Success, audit.ErrorCode, audit.Operation));
        if (path == EmbeddingsPath)
        {
            Assert.DoesNotContain(_api.Ai.Sent, r => r.Path == AnswerPath);
        }

        _api.Ai.Respond = null;
        _api.Ai.Sent.Clear();

        Assert.Equal("Completed", (await FinishedAsync(AskAsync(patientId, Question))).Status);
        Assert.Equal(path == EmbeddingsPath ? 2 : 1, _api.Ai.Sent.Count(r => r.Path == EmbeddingsPath));
    }

    [Fact]
    public async Task A_visit_that_cannot_be_embedded_fails_the_question_and_keeps_the_others()
    {
        var patientId = await CreatePatientAsync();
        await SignVisitAsync(patientId, Note.Of("Broken"));
        await SignVisitAsync(patientId, Note.Of("Good"));
        _api.Ai.Respond = request => request.Body.Contains("Broken", StringComparison.Ordinal)
            ? StubAiService.Json("""{"code":"embedding_rejected","message":"x"}""", HttpStatusCode.BadGateway)
            : null;

        var failed = await FinishedAsync(AskAsync(patientId, Question));

        Assert.Equal("Failed", failed.Status);
        Assert.Equal("embedding_rejected", Assert.Single(await AuditAsync(patientId)).ErrorCode);
        Assert.DoesNotContain(_api.Ai.Sent, r => r.Path == AnswerPath);

        _api.Ai.Respond = null;
        _api.Ai.Sent.Clear();

        Assert.Equal("Completed", (await FinishedAsync(AskAsync(patientId, Question))).Status);
        Assert.Contains("Broken Plan", Texts(_api.Ai.Sent[0]));
        Assert.DoesNotContain(_api.Ai.Sent.Take(_api.Ai.Sent.Count - 1), r => r.Body.Contains("Good", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_model_and_language_saved_when_the_job_runs_are_used_and_no_identifier_is_sent()
    {
        var patientId = await SignedPatientAsync();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _api.Ai.Override = async token =>
        {
            await release.Task.WaitAsync(token);
            return StubAiService.Json(StubAiService.DraftJson);
        };
        var blocking = await JobClient.AcceptedIdAsync(
            await PostAsync($"/api/visits/{await CreateVisitAsync(patientId)}/ai/soap-draft", null, null), Ct);
        await JobClient.UntilAsync(_api.Doctor, blocking, j => j.Status == "Running", Ct);
        var waiting = await JobClient.AcceptedIdAsync(await AskAsync(patientId, Question), Ct);
        var mrn = (await _api.Doctor.GetFromJsonAsync<JsonElement>(Url($"/api/patients/{patientId}"), Ct)).GetProperty("mrn").GetString()!;
        await SignVisitAsync(patientId, Note.Of("Later"));
        try
        {
            _api.Ai.Override = null;
            await SetSettingsAsync("ollama", "other:1b");
            await SetLanguageAsync("ar");
            release.SetResult();

            var job = await JobClient.UntilAsync(_api.Doctor, waiting, j => j.Status is "Completed" or "Failed", Ct);

            Assert.Equal(("other:1b", 2), (Result(job).Model, Result(job).VisitsSearched));
        }
        finally
        {
            release.TrySetResult();
            await SetSettingsAsync("unsloth", "unsloth/Qwen3.5-4B-GGUF");
            await SetLanguageAsync("en");
        }

        var answer = _api.Ai.Sent.Single(r => r.Path == AnswerPath);
        Assert.Contains("\"language\":\"ar\"", answer.Body, StringComparison.Ordinal);
        Assert.Equal("other:1b", (await AuditAsync(patientId)).Single(a => a.Operation == AiOperation.Question).Model);
        foreach (var request in _api.Ai.Sent)
        {
            foreach (var identifier in new[] { "Zaynab", "Qasimi", mrn, "+962 7 9000", "1990-03-04", patientId.ToString() })
            {
                Assert.DoesNotContain(identifier, request.Body, StringComparison.OrdinalIgnoreCase);
            }
        }
    }

    [Fact]
    public async Task A_stopped_embedding_server_leaves_summaries_working_after_its_circuit_opens()
    {
        using var ai = new StubAiService();
        ai.Respond = request => request.Path == EmbeddingsPath ? throw new HttpRequestException("refused") : null;
        await using var host = await _api.SeparateHostAsync(ai, circuitMinimumCalls: 3);
        using var doctor = await TestData.LoginAsync(host, Ct);
        var patientId = await SignedPatientAsync(doctor);

        for (var i = 0; i < 2; i++)
        {
            var job = await JobClient.FinishedAsync(
                doctor, doctor.PostAsJsonAsync(Url($"/api/patients/{patientId}/ai/questions"), new { question = Question }, Ct), Ct);
            Assert.Equal("Failed", job.Status);
        }

        var summary = await JobClient.FinishedAsync(
            doctor, doctor.PostAsync(Url($"/api/patients/{patientId}/ai/summary"), null, Ct), Ct);

        Assert.Equal("Completed", summary.Status);
        await using var scope = host.Services.CreateAsyncScope();
        var codes = await scope.ServiceProvider.GetRequiredService<CopilotDbContext>().AiAuditLogs
            .AsNoTracking().OrderBy(a => a.Id).Select(a => a.ErrorCode).ToListAsync(Ct);
        Assert.Equal(["unreachable", "circuit_open", null], codes);
    }

    [Fact]
    public async Task The_question_and_the_passages_are_in_no_log_or_trace()
    {
        var logs = new LogRecorder();
        var spans = new SpanRecorder();
        using var ai = new StubAiService();
        await using var separate = await _api.SeparateHostAsync(ai, circuitMinimumCalls: 100_000);
        await using var host = separate.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("OTEL_EXPORTER_OTLP_ENDPOINT", "http://127.0.0.1:1");
            builder.UseSetting("Logging:LogLevel:Default", "Trace");
            builder.UseSetting("Logging:LogLevel:Microsoft.AspNetCore", "Trace");
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton<ILoggerProvider>(logs);
                services.ConfigureOpenTelemetryTracerProvider(tracing => tracing.AddProcessor(spans));
            });
        });
        using var doctor = host.CreateClient();
        (await doctor.PostAsJsonAsync(
            Url("/api/auth/login"), new { email = "doctor@hospital.local", password = "Doctor-Pass-1!" }, Ct)).EnsureSuccessStatusCode();
        var patientId = await CreatePatientAsync(doctor);
        await SignVisitAsync(doctor, patientId, Note.Of("Xylophone"));
        var url = Url($"/api/patients/{patientId}/ai/questions");
        logs.Clear();

        var job = await JobClient.FinishedAsync(doctor, doctor.PostAsJsonAsync(url, new { question = "Quetzalcoatl?" }, Ct), Ct);
        ai.Respond = request => request.Path == AnswerPath ? StubAiService.Json("""{"code":"provider_unavailable"}""", HttpStatusCode.ServiceUnavailable) : null;
        var failed = await JobClient.FinishedAsync(doctor, doctor.PostAsJsonAsync(url, new { question = "Quetzalcoatl?" }, Ct), Ct);

        Assert.Equal(("Completed", "Failed"), (job.Status, failed.Status));
        Assert.Contains(logs.Lines, line => line.Contains("AiAuditLogs", StringComparison.Ordinal));
        Assert.Contains(spans.Lines, line => line.Contains("Question", StringComparison.Ordinal));
        foreach (var line in logs.Lines.Concat(spans.Lines))
        {
            Assert.DoesNotContain("Quetzalcoatl", line, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Xylophone", line, StringComparison.OrdinalIgnoreCase);
        }
    }

    private void Answers(string answer) => Reply(JsonSerializer.Serialize(
        new { answered = true, answer, provider = "unsloth", model = "m", latencyMs = 5 }));

    private void Reply(string json) =>
        _api.Ai.Respond = request => request.Path == AnswerPath ? StubAiService.Json(json) : null;

    private static string[] Texts(SentRequest request)
    {
        using var body = JsonDocument.Parse(request.Body);
        return [.. body.RootElement.GetProperty("texts").EnumerateArray().Select(t => t.GetString()!)];
    }

    private List<Passage> SentPassages()
    {
        using var body = JsonDocument.Parse(_api.Ai.Sent.Last(r => r.Path == AnswerPath).Body);
        return [.. body.RootElement.GetProperty("passages").Deserialize<Passage[]>(JsonSerializerOptions.Web)!];
    }

    private static AnswerResult Result(JobView job)
    {
        Assert.Equal("Completed", job.Status);
        return job.Result!.Value.Deserialize<AnswerResult>(JsonSerializerOptions.Web)!;
    }

    private Task<HttpResponseMessage> AskAsync(Guid patientId, string question, string? key = null) =>
        PostAsync($"/api/patients/{patientId}/ai/questions", new { question }, key);

    private async Task<HttpResponseMessage> PostAsync(string path, object? body, string? key)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, Url(path))
        {
            Content = body is null ? null : JsonContent.Create(body),
        };
        if (key is not null)
        {
            request.Headers.Add("Idempotency-Key", key);
        }

        return await _api.Doctor.SendAsync(request, Ct);
    }

    private Task<JobView> FinishedAsync(Task<HttpResponseMessage> accepted) => JobClient.FinishedAsync(_api.Doctor, accepted, Ct);

    private Task<Guid> CreatePatientAsync() => CreatePatientAsync(_api.Doctor);

    private static async Task<Guid> CreatePatientAsync(HttpClient doctor) => await IdAsync(await doctor.PostAsJsonAsync(
        Url("/api/patients"),
        new { firstName = "Zaynab", lastName = "Qasimi", dateOfBirth = "1990-03-04", sex = "Female", phone = "+962 7 9000" },
        Ct));

    private Task<Guid> SignedPatientAsync() => SignedPatientAsync(_api.Doctor);

    private static async Task<Guid> SignedPatientAsync(HttpClient doctor)
    {
        var patientId = await CreatePatientAsync(doctor);
        await SignVisitAsync(doctor, patientId, Note.Of("Seen"));
        return patientId;
    }

    private Task<Guid> CreateVisitAsync(Guid patientId) => CreateVisitAsync(_api.Doctor, patientId);

    private static async Task<Guid> CreateVisitAsync(HttpClient doctor, Guid patientId) =>
        await IdAsync(await doctor.PostAsJsonAsync(Url("/api/visits"), new { patientId, rawNotes = "raw" }, Ct));

    private async Task<Guid> CreateDraftAsync(Guid patientId, Note note)
    {
        var id = await CreateVisitAsync(patientId);
        await SaveAsync(_api.Doctor, id, note);
        return id;
    }

    private Task<Guid> SignVisitAsync(Guid patientId, Note note) => SignVisitAsync(_api.Doctor, patientId, note);

    private static async Task<Guid> SignVisitAsync(HttpClient doctor, Guid patientId, Note note)
    {
        var id = await CreateVisitAsync(doctor, patientId);
        await SaveAsync(doctor, id, note);
        var version = await VersionAsync(doctor, id);
        (await doctor.PostAsJsonAsync(Url($"/api/visits/{id}/sign"), new { version }, Ct)).EnsureSuccessStatusCode();
        return id;
    }

    private static async Task SaveAsync(HttpClient doctor, Guid visitId, Note note)
    {
        var version = await VersionAsync(doctor, visitId);
        var update = new { version, rawNotes = "raw", note.Subjective, note.Objective, note.Assessment, note.Plan };
        (await doctor.PutAsJsonAsync(Url($"/api/visits/{visitId}"), update, Ct)).EnsureSuccessStatusCode();
    }

    private static async Task<uint> VersionAsync(HttpClient doctor, Guid visitId) =>
        (await doctor.GetFromJsonAsync<JsonElement>(Url($"/api/visits/{visitId}"), Ct)).GetProperty("version").GetUInt32();

    private async Task SetSettingsAsync(string provider, string model) =>
        (await _api.Admin.PutAsJsonAsync(Url("/api/admin/ai/settings"), new { provider, model }, Ct)).EnsureSuccessStatusCode();

    private async Task SetLanguageAsync(string language) =>
        (await _api.Doctor.PutAsJsonAsync(Url("/api/auth/me/language"), new { language }, Ct)).EnsureSuccessStatusCode();

    private async Task<List<AiAuditLog>> AuditAsync(Guid patientId)
    {
        await using var scope = _api.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<CopilotDbContext>();
        return await db.AiAuditLogs.AsNoTracking().Where(a => a.PatientId == patientId).ToListAsync(Ct);
    }

    private static async Task AssertKeyReusedAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("ai_jobs.key_reused", (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString());
    }

    private static async Task<Guid> IdAsync(HttpResponseMessage response)
    {
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid();
    }

    private static Uri Url(string path) => new(path, UriKind.Relative);

    private sealed class SpanRecorder : BaseProcessor<Activity>
    {
        private readonly ConcurrentQueue<string> _lines = new();

        public string[] Lines => [.. _lines];

        public override void OnEnd(Activity data)
        {
            var tags = data.TagObjects.Concat(data.Events.SelectMany(e => e.Tags)).Select(tag => $"{tag.Key}={tag.Value}");
            _lines.Enqueue($"{data.Source.Name} {data.DisplayName} {data.StatusDescription} {string.Join(' ', tags)}");
        }
    }

    private sealed class LogRecorder : ILoggerProvider, ILogger
    {
        private readonly ConcurrentQueue<string> _lines = new();

        public string[] Lines => [.. _lines];

        public void Clear() => _lines.Clear();

        public ILogger CreateLogger(string categoryName) => this;

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            _lines.Enqueue($"{formatter(state, exception)} {exception}");

        public void Dispose()
        {
        }
    }

    private sealed record Note(string Subjective, string Objective, string Assessment, string Plan)
    {
        public static Note Of(string word) =>
            new($"{word} Subjective", $"{word} Objective", $"{word} Assessment", $"{word} Plan");
    }

    private sealed record Passage(int Number, string Date, string Section, string Text);

    private sealed record Source(int Number, Guid VisitId, string Date, string Section, string Text);

    private sealed record AnswerResult(
        [property: System.Text.Json.Serialization.JsonPropertyName("answer")] string? Text,
        int VisitsSearched,
        string? Model,
        Source[] Sources);
}
