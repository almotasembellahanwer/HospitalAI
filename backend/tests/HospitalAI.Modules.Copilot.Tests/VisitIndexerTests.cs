using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HospitalAI.Modules.Copilot.Application;
using Microsoft.Extensions.DependencyInjection;

namespace HospitalAI.Modules.Copilot.Tests;

public sealed class VisitIndexerTests(CopilotFixture api) : IClassFixture<CopilotFixture>
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_signed_visit_with_full_sections_is_embedded_in_batches_and_saved_in_full()
    {
        var (patient, visit) = await CreateSignedVisitAsync(new string('a', 8000));
        api.Ai.Reset();

        var result = await IndexAsync(patient, visit);

        Assert.True(result.IsSuccess);
        var batches = api.Ai.Sent.Select(Texts).ToList();
        Assert.Equal([16, 16, 8], batches.Select(b => b.Length));
        Assert.All(batches.SelectMany(b => b), t => Assert.InRange(t.Length, 1, 1000));
        Assert.True(await IsIndexedAsync(visit));
    }

    [Fact]
    public async Task A_failed_batch_saves_nothing_and_gives_the_reason()
    {
        var (patient, visit) = await CreateSignedVisitAsync(new string('a', 8000));
        api.Ai.Reset();
        api.Ai.Override = _ => Task.FromResult(api.Ai.Sent.Count == 1
            ? StubAiService.Embeddings(api.Ai.Sent[0].Body)
            : StubAiService.Json("""{"code":"embedding_rejected"}""", HttpStatusCode.BadGateway));

        var result = await IndexAsync(patient, visit);

        Assert.Equal("embedding_rejected", result.Error?.Code);
        Assert.False(await IsIndexedAsync(visit));
    }

    [Fact]
    public async Task A_draft_or_another_patients_visit_is_never_sent()
    {
        var (_, signed) = await CreateSignedVisitAsync("Cough.");
        var patient = await CreatePatientAsync();
        var draft = await CreateVisitAsync(patient);
        api.Ai.Reset();

        await IndexAsync(patient, draft);
        await IndexAsync(patient, signed);

        Assert.Empty(api.Ai.Sent);
        Assert.False(await IsIndexedAsync(draft));
        Assert.False(await IsIndexedAsync(signed));
    }

    private static string[] Texts(SentRequest request)
    {
        using var body = JsonDocument.Parse(request.Body);
        return [.. body.RootElement.GetProperty("texts").EnumerateArray().Select(t => t.GetString()!)];
    }

    private async Task<Shared.Kernel.Result> IndexAsync(Guid patient, Guid visit)
    {
        await using var scope = api.Factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<VisitIndexer>().IndexAsync(patient, visit, Ct);
    }

    private async Task<bool> IsIndexedAsync(Guid visit)
    {
        await using var scope = api.Factory.Services.CreateAsyncScope();
        var index = scope.ServiceProvider.GetRequiredService<IPassageIndex>();
        return (await index.GetIndexedVisitIdsAsync([visit], "bge-m3", Ct)).Contains(visit);
    }

    private async Task<Guid> CreatePatientAsync()
    {
        var response = await api.Doctor.PostAsJsonAsync(
            Url("/api/patients"), new { firstName = "Sara", lastName = "Haddad", dateOfBirth = "1990-03-04", sex = "Female" }, Ct);
        return await IdAsync(response);
    }

    private async Task<Guid> CreateVisitAsync(Guid patient) =>
        await IdAsync(await api.Doctor.PostAsJsonAsync(Url("/api/visits"), new { patientId = patient, rawNotes = "raw" }, Ct));

    private async Task<(Guid Patient, Guid Visit)> CreateSignedVisitAsync(string section)
    {
        var patient = await CreatePatientAsync();
        var visit = await CreateVisitAsync(patient);
        var update = new
        {
            version = await VersionAsync(visit),
            rawNotes = "raw",
            subjective = section,
            objective = section,
            assessment = section,
            plan = section,
        };
        (await api.Doctor.PutAsJsonAsync(Url($"/api/visits/{visit}"), update, Ct)).EnsureSuccessStatusCode();
        var sign = new { version = await VersionAsync(visit) };
        (await api.Doctor.PostAsJsonAsync(Url($"/api/visits/{visit}/sign"), sign, Ct)).EnsureSuccessStatusCode();
        return (patient, visit);
    }

    private async Task<uint> VersionAsync(Guid visit) =>
        (await api.Doctor.GetFromJsonAsync<JsonElement>(Url($"/api/visits/{visit}"), Ct)).GetProperty("version").GetUInt32();

    private static async Task<Guid> IdAsync(HttpResponseMessage response)
    {
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid();
    }

    private static Uri Url(string path) => new(path, UriKind.Relative);
}
