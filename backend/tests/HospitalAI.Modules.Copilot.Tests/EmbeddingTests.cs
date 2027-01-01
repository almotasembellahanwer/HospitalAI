using System.Net;
using System.Text.Json;
using HospitalAI.Modules.Copilot.Application;
using Microsoft.Extensions.DependencyInjection;

namespace HospitalAI.Modules.Copilot.Tests;

public sealed class EmbeddingTests(CopilotFixture api) : IClassFixture<CopilotFixture>
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Texts_are_sent_with_the_configured_model_and_nothing_else()
    {
        api.Ai.Reset();

        var result = await EmbedAsync(api.Factory, ["cough", "سعال"]);

        Assert.Equal(2, result.Value.Count);
        var sent = Assert.Single(api.Ai.Sent);
        Assert.Equal("/v1/embeddings", sent.Path);
        Assert.Equal("test-key", sent.ApiKey);
        using var body = JsonDocument.Parse(sent.Body);
        Assert.Equal(["model", "texts"], body.RootElement.EnumerateObject().Select(p => p.Name));
        Assert.Equal("bge-m3", body.RootElement.GetProperty("model").GetString());
        Assert.Equal(["cough", "سعال"], body.RootElement.GetProperty("texts").EnumerateArray().Select(t => t.GetString()!));
    }

    [Theory]
    [InlineData("another-model", 1, 1024, "0")]
    [InlineData("bge-m3", 2, 1024, "0")]
    [InlineData("bge-m3", 0, 1024, "0")]
    [InlineData("bge-m3", 1, 1023, "0")]
    [InlineData("bge-m3", 1, 1025, "0")]
    [InlineData("bge-m3", 1, 1024, "1e39")]
    [InlineData("bge-m3", 1, 1024, "null")]
    public async Task A_wrong_response_is_invalid(string model, int count, int dimensions, string value)
    {
        api.Ai.Reset();
        var vector = $"[{string.Join(',', Enumerable.Repeat(value, dimensions))}]";
        var json = $$"""{"model":"{{model}}","vectors":[{{string.Join(',', Enumerable.Repeat(vector, count))}}]}""";
        api.Ai.Override = _ => Task.FromResult(StubAiService.Json(json));

        var result = await EmbedAsync(api.Factory, ["cough"]);

        Assert.Equal("invalid_response", result.Error?.Code);
    }

    [Theory]
    [InlineData("""{"model":"bge-m3"}""")]
    [InlineData("""{"vectors":[]}""")]
    [InlineData("""{"model":"bge-m3","vectors":[null]}""")]
    public async Task A_missing_field_is_invalid(string json)
    {
        api.Ai.Reset();
        api.Ai.Override = _ => Task.FromResult(StubAiService.Json(json));

        var result = await EmbedAsync(api.Factory, ["cough"]);

        Assert.Equal("invalid_response", result.Error?.Code);
    }

    [Fact]
    public async Task Rejected_texts_are_neither_retried_nor_counted_by_the_circuit()
    {
        using var ai = new StubAiService();
        ai.Override = _ => Task.FromResult(StubAiService.Json("""{"code":"embedding_rejected"}""", HttpStatusCode.BadGateway));
        await using var host = await api.SeparateHostAsync(ai, circuitMinimumCalls: 2);

        for (var i = 0; i < 5; i++)
        {
            Assert.Equal("embedding_rejected", (await EmbedAsync(host, ["cough"])).Error?.Code);
        }

        Assert.Equal(5, ai.Sent.Count);
    }

    [Fact]
    public async Task An_open_embedding_circuit_leaves_the_other_ai_calls_working()
    {
        using var ai = new StubAiService();
        ai.Override = _ => Task.FromResult(StubAiService.Json("""{"code":"provider_unavailable"}""", HttpStatusCode.ServiceUnavailable));
        await using var host = await api.SeparateHostAsync(ai, circuitMinimumCalls: 2);

        var codes = new List<string?>();
        for (var i = 0; i < 3; i++)
        {
            codes.Add((await EmbedAsync(host, ["cough"])).Error?.Code);
        }

        ai.Override = null;

        Assert.Equal("circuit_open", codes[^1]);
        await using var scope = host.Services.CreateAsyncScope();
        var providers = await scope.ServiceProvider.GetRequiredService<IAiClient>().GetProvidersAsync(Ct);
        Assert.True(providers.IsSuccess);
    }

    private static async Task<Shared.Kernel.Result<IReadOnlyList<float[]>>> EmbedAsync(CopilotHostFactory host, IReadOnlyList<string> texts)
    {
        await using var scope = host.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IEmbeddingClient>().EmbedAsync(texts, Ct);
    }
}
