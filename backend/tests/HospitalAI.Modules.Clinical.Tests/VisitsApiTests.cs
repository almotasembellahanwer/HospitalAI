using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HospitalAI.Modules.Clinical.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace HospitalAI.Modules.Clinical.Tests;

public class VisitsApiTests(ApiFixture api) : IClassFixture<ApiFixture>
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Draft_update_sign_then_read_only()
    {
        var patientId = await CreatePatientAsync();
        var id = await CreateVisitAsync(patientId, "cough 3 days");
        var draft = await GetVisitAsync(id);
        Assert.Equal("Draft", draft.Status);
        Assert.Equal("cough 3 days", draft.RawNotes);
        Assert.Equal(ClinicalHostFactory.Now, draft.CreatedAt);

        await ExpectAsync(HttpStatusCode.NoContent, UpdateAsync(id, draft.Version, aiModel: "qwen2.5:7b"));
        var updated = await GetVisitAsync(id);
        Assert.NotEqual(draft.Version, updated.Version);
        Assert.Equal(("S", "O", "A", "P"), (updated.Subjective, updated.Objective, updated.Assessment, updated.Plan));
        Assert.True(updated.AiDrafted);
        Assert.Equal("qwen2.5:7b", updated.AiModel);

        await ExpectAsync(HttpStatusCode.NoContent, SignAsync(id, updated.Version));
        var signed = await GetVisitAsync(id);
        Assert.Equal("Signed", signed.Status);
        Assert.Equal(ClinicalHostFactory.Now, signed.SignedAt);

        await ExpectProblemAsync(HttpStatusCode.Conflict, "visits.already_signed", UpdateAsync(id, signed.Version));
        await ExpectProblemAsync(HttpStatusCode.Conflict, "visits.already_signed", SignAsync(id, signed.Version));
        Assert.Equal(signed, await GetVisitAsync(id));
    }

    [Fact]
    public async Task A_stale_version_is_rejected_and_changes_nothing()
    {
        var id = await CreateVisitAsync(await CreatePatientAsync(), "raw");
        var first = await GetVisitAsync(id);
        await ExpectAsync(HttpStatusCode.NoContent, UpdateAsync(id, first.Version));
        var current = await GetVisitAsync(id);

        await ExpectProblemAsync(HttpStatusCode.Conflict, "visits.stale", UpdateAsync(id, first.Version, plan: "lost update"));
        await ExpectProblemAsync(HttpStatusCode.Conflict, "visits.stale", SignAsync(id, first.Version));

        Assert.Equal(current, await GetVisitAsync(id));
    }

    [Fact]
    public async Task Of_many_saves_at_once_exactly_one_wins()
    {
        var id = await CreateVisitAsync(await CreatePatientAsync(), "raw");
        var version = (await GetVisitAsync(id)).Version;

        var responses = await Task.WhenAll(Enumerable.Range(0, 8).Select(i => UpdateAsync(id, version, plan: $"plan {i}")));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.NoContent);
        Assert.Equal(7, responses.Count(r => r.StatusCode == HttpStatusCode.Conflict));
    }

    [Fact]
    public async Task Signing_an_incomplete_note_is_400()
    {
        var id = await CreateVisitAsync(await CreatePatientAsync(), "raw");

        await ExpectProblemAsync(HttpStatusCode.BadRequest, "visits.incomplete", SignAsync(id, (await GetVisitAsync(id)).Version));
    }

    [Fact]
    public async Task Another_doctor_can_read_but_not_change_a_note()
    {
        var id = await CreateVisitAsync(await CreatePatientAsync(), "raw");
        var version = (await GetVisitAsync(id)).Version;

        await ExpectAsync(HttpStatusCode.OK, api.OtherDoctor.GetAsync(Url($"/api/visits/{id}"), Ct));
        await ExpectProblemAsync(HttpStatusCode.Forbidden, "visits.not_owner", UpdateAsync(id, version, client: api.OtherDoctor));
        await ExpectProblemAsync(HttpStatusCode.Forbidden, "visits.not_owner", SignAsync(id, version, api.OtherDoctor));
    }

    [Fact]
    public async Task Text_limits_apply_to_create_and_update()
    {
        var patientId = await CreatePatientAsync();
        var id = await CreateVisitAsync(patientId, new string('a', 8000));
        var version = (await GetVisitAsync(id)).Version;

        await ExpectAsync(HttpStatusCode.BadRequest, PostVisitAsync(patientId, new string('a', 8001)));
        await ExpectAsync(HttpStatusCode.BadRequest, UpdateAsync(id, version, plan: new string('a', 8001)));
        await ExpectAsync(HttpStatusCode.BadRequest, UpdateAsync(id, null));
        await ExpectAsync(HttpStatusCode.BadRequest, SignAsync(id, null));
    }

    [Fact]
    public async Task Unknown_patients_and_visits_are_404()
    {
        var unknown = Guid.NewGuid();

        await ExpectAsync(HttpStatusCode.NotFound, PostVisitAsync(unknown, "raw"));
        await ExpectAsync(HttpStatusCode.NotFound, api.Doctor.GetAsync(Url($"/api/patients/{unknown}/visits"), Ct));
        await ExpectAsync(HttpStatusCode.NotFound, api.Doctor.GetAsync(Url($"/api/visits/{unknown}"), Ct));
        await ExpectAsync(HttpStatusCode.NotFound, UpdateAsync(unknown, 1));
        await ExpectAsync(HttpStatusCode.NotFound, SignAsync(unknown, 1));
        await ExpectAsync(HttpStatusCode.BadRequest, PostVisitAsync(null, "raw"));
    }

    [Fact]
    public async Task The_list_holds_only_this_patients_visits_newest_first()
    {
        var patientId = await CreatePatientAsync();
        await CreateVisitAsync(await CreatePatientAsync(), "someone else");
        var first = await CreateVisitAsync(patientId, "one");
        await Task.Delay(5, Ct); // ids are time-ordered to the millisecond and break the tie on CreatedAt
        var second = await CreateVisitAsync(patientId, "two");

        var visits = await api.Doctor.GetFromJsonAsync<List<VisitItem>>(Url($"/api/patients/{patientId}/visits"), Ct);

        Assert.Equal([second, first], visits!.Select(v => v.Id));
    }

    [Fact]
    public async Task Every_route_needs_a_doctor()
    {
        var id = Guid.NewGuid();
        foreach (var (client, expected) in new[] { (api.Anonymous, HttpStatusCode.Unauthorized), (api.Admin, HttpStatusCode.Forbidden) })
        {
            await ExpectAsync(expected, client.GetAsync(Url($"/api/patients/{id}/visits"), Ct));
            await ExpectAsync(expected, client.GetAsync(Url($"/api/visits/{id}"), Ct));
            await ExpectAsync(expected, client.PostAsJsonAsync(Url("/api/visits"), new { }, Ct));
            await ExpectAsync(expected, UpdateAsync(id, null, client: client));
            await ExpectAsync(expected, SignAsync(id, null, client));
        }
    }

    [Fact]
    public async Task The_contract_returns_only_recent_signed_visits()
    {
        var patientId = await CreatePatientAsync();
        await CreateVisitAsync(patientId, "still a draft");
        for (var i = 0; i < 3; i++)
        {
            var id = await CreateVisitAsync(patientId, "raw");
            await ExpectAsync(HttpStatusCode.NoContent, UpdateAsync(id, (await GetVisitAsync(id)).Version, plan: $"plan {i}"));
            await ExpectAsync(HttpStatusCode.NoContent, SignAsync(id, (await GetVisitAsync(id)).Version));
            await Task.Delay(5, Ct);
        }

        await using var scope = api.Factory.Services.CreateAsyncScope();
        var clinical = scope.ServiceProvider.GetRequiredService<IClinicalModule>();
        var visits = await clinical.GetRecentSignedVisitsAsync(patientId, 2, Ct);

        Assert.Equal(["plan 2", "plan 1"], visits.Select(v => v.Plan));
        Assert.All(visits, v => Assert.Equal(new DateOnly(2026, 6, 15), v.Date));
    }

    [Fact]
    public async Task The_contract_lists_the_ids_of_one_patients_signed_visits_newest_first()
    {
        var patientId = await CreatePatientAsync();
        await CreateVisitAsync(patientId, "still a draft");
        var older = await CreateSignedVisitAsync(patientId, "older");
        var newer = await CreateSignedVisitAsync(patientId, "newer");
        await CreateSignedVisitAsync(await CreatePatientAsync(), "someone else");

        var ids = await WithClinicalAsync(c => c.GetSignedVisitIdsAsync(patientId, Ct));

        Assert.Equal([newer, older], ids);
    }

    [Fact]
    public async Task The_contract_pages_through_all_signed_visits_newest_first()
    {
        var firstPatient = await CreatePatientAsync();
        var secondPatient = await CreatePatientAsync();
        var older = await CreateSignedVisitAsync(firstPatient, "older");
        var newer = await CreateSignedVisitAsync(secondPatient, "newer");
        var draft = await CreateVisitAsync(firstPatient, "still a draft");

        var all = new List<SignedVisitRefDto>();
        IReadOnlyList<SignedVisitRefDto> page;
        do
        {
            page = await WithClinicalAsync(c => c.ListSignedVisitsAsync(all.Count, 2, Ct));
            Assert.InRange(page.Count, 0, 2);
            all.AddRange(page);
        }
        while (page.Count > 0);

        Assert.Equal([new SignedVisitRefDto(newer, secondPatient), new SignedVisitRefDto(older, firstPatient)], all.Take(2));
        Assert.DoesNotContain(all, v => v.VisitId == draft);
        Assert.Equal(all.Count, all.Select(v => v.VisitId).Distinct().Count());
    }

    [Fact]
    public async Task The_contract_returns_the_text_of_the_asked_signed_visits_of_one_patient()
    {
        var patientId = await CreatePatientAsync();
        var draft = await CreateVisitAsync(patientId, "still a draft");
        var asked = await CreateSignedVisitAsync(patientId, "asked plan");
        await CreateSignedVisitAsync(patientId, "not asked");
        var other = await CreateSignedVisitAsync(await CreatePatientAsync(), "someone else");

        var visits = await WithClinicalAsync(c => c.GetSignedVisitsAsync(patientId, [draft, asked, other], Ct));

        Assert.Equal([new SignedVisitTextDto(asked, new DateOnly(2026, 6, 15), "S", "O", "A", "asked plan")], visits);
    }

    [Fact]
    public async Task The_schema_has_no_foreign_key_to_another_schema()
    {
        await using var connection = new NpgsqlConnection(api.ConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand(
            "SELECT count(*) FROM pg_constraint c JOIN pg_class t ON t.oid = c.conrelid JOIN pg_namespace n ON n.oid = t.relnamespace " +
            "WHERE c.contype = 'f' AND n.nspname = 'clinical'",
            connection);

        Assert.Equal(0L, await command.ExecuteScalarAsync(Ct));
    }

    private async Task<Guid> CreateSignedVisitAsync(Guid patientId, string plan)
    {
        var id = await CreateVisitAsync(patientId, "raw");
        await ExpectAsync(HttpStatusCode.NoContent, UpdateAsync(id, (await GetVisitAsync(id)).Version, plan: plan));
        await ExpectAsync(HttpStatusCode.NoContent, SignAsync(id, (await GetVisitAsync(id)).Version));
        await Task.Delay(5, Ct);
        return id;
    }

    private async Task<T> WithClinicalAsync<T>(Func<IClinicalModule, Task<T>> action)
    {
        await using var scope = api.Factory.Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<IClinicalModule>());
    }

    private async Task<Guid> CreatePatientAsync()
    {
        var response = await api.Doctor.PostAsJsonAsync(
            Url("/api/patients"), new { firstName = "Sara", lastName = "Haddad", dateOfBirth = "1990-03-04", sex = "Female" }, Ct);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<Created>(Ct))!.Id;
    }

    private Task<HttpResponseMessage> PostVisitAsync(Guid? patientId, string rawNotes) =>
        api.Doctor.PostAsJsonAsync(Url("/api/visits"), new { patientId, rawNotes }, Ct);

    private async Task<Guid> CreateVisitAsync(Guid patientId, string rawNotes)
    {
        var response = await PostVisitAsync(patientId, rawNotes);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<Created>(Ct))!.Id;
    }

    private async Task<Visit> GetVisitAsync(Guid id) => (await api.Doctor.GetFromJsonAsync<Visit>(Url($"/api/visits/{id}"), Ct))!;

    private Task<HttpResponseMessage> UpdateAsync(
        Guid id, uint? version, string plan = "P", string? aiModel = null, HttpClient? client = null) =>
        (client ?? api.Doctor).PutAsJsonAsync(
            Url($"/api/visits/{id}"),
            new { version, rawNotes = "raw", subjective = "S", objective = "O", assessment = "A", plan, aiModel },
            Ct);

    private Task<HttpResponseMessage> SignAsync(Guid id, uint? version, HttpClient? client = null) =>
        (client ?? api.Doctor).PostAsJsonAsync(Url($"/api/visits/{id}/sign"), new { version }, Ct);

    private static async Task ExpectAsync(HttpStatusCode expected, Task<HttpResponseMessage> call) =>
        Assert.Equal(expected, (await call).StatusCode);

    private static async Task ExpectProblemAsync(HttpStatusCode expected, string code, Task<HttpResponseMessage> call)
    {
        var response = await call;
        Assert.Equal(expected, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(code, (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("code").GetString());
    }

    private static Uri Url(string path) => new(path, UriKind.Relative);

    private sealed record Created(Guid Id);

    private sealed record VisitItem(Guid Id);

    private sealed record Visit(
        string RawNotes, string Subjective, string Objective, string Assessment, string Plan, string Status,
        bool AiDrafted, string? AiModel, DateTimeOffset CreatedAt, DateTimeOffset? SignedAt, uint Version);
}
