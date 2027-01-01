using System.Net.Http.Json;
using System.Text.Json;
using HospitalAI.Modules.Copilot.Application;
using HospitalAI.Shared.Kernel;
using Microsoft.Extensions.Logging;
using Polly.CircuitBreaker;

namespace HospitalAI.Modules.Copilot.Infrastructure;

internal sealed partial class AiServiceClient(HttpClient http, EmbeddingSettings embedding, ILogger<AiServiceClient> logger)
    : IAiClient, IEmbeddingClient
{
    public const string ApiKeyHeader = "X-Api-Key";

    // Strict, so a response with a missing or null field is a failure instead of a half-empty draft.
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
    };

    public Task<Result<IReadOnlyList<AiProviderDto>>> GetProvidersAsync(CancellationToken cancellationToken) =>
        SendAsync<IReadOnlyList<AiProviderDto>>(HttpMethod.Get, "v1/providers", null, cancellationToken);

    public Task<Result<AiSoapDraft>> DraftSoapAsync(AiSoapDraftRequest request, CancellationToken cancellationToken) =>
        SendAsync<AiSoapDraft>(HttpMethod.Post, "v1/notes/soap-draft", JsonContent.Create(request, options: Json), cancellationToken);

    public Task<Result<AiSummary>> SummarizeAsync(AiSummaryRequest request, CancellationToken cancellationToken) =>
        SendAsync<AiSummary>(HttpMethod.Post, "v1/summaries/patient-history", JsonContent.Create(request, options: Json), cancellationToken);

    public Task<Result<AiAnswer>> AnswerAsync(AiQuestionRequest request, CancellationToken cancellationToken) =>
        SendAsync<AiAnswer>(HttpMethod.Post, "v1/answers/patient-question", JsonContent.Create(request, options: Json), cancellationToken);

    public async Task<Result<IReadOnlyList<float[]>>> EmbedAsync(
        IReadOnlyList<string> texts, CancellationToken cancellationToken)
    {
        const string path = "v1/embeddings";
        var content = JsonContent.Create(new EmbeddingRequest(embedding.Model, texts), options: Json);
        var result = await SendAsync<EmbeddingResponse>(HttpMethod.Post, path, content, cancellationToken);
        if (!result.IsSuccess)
        {
            return result.Error!;
        }

        var (model, vectors) = result.Value;
        return model == embedding.Model && vectors.Length == texts.Count && vectors.All(IsUsable)
            ? Result<IReadOnlyList<float[]>>.Success(vectors)
            : Fail<IReadOnlyList<float[]>>(path, "invalid_response");
    }

    private static bool IsUsable(float[]? vector) =>
        vector is { Length: EmbeddingSettings.Dimensions } && vector.All(float.IsFinite);

    private async Task<Result<T>> SendAsync<T>(
        HttpMethod method, string path, HttpContent? content, CancellationToken cancellationToken)
        where T : class
    {
        try
        {
            using var request = new HttpRequestMessage(method, path) { Content = content };
            using var response = await http.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                return Fail<T>(path, await ReadErrorCodeAsync(response, cancellationToken));
            }

            var value = await response.Content.ReadFromJsonAsync<T>(Json, cancellationToken);
            return value is null ? Fail<T>(path, "invalid_response") : Result<T>.Success(value);
        }
        catch (JsonException)
        {
            return Fail<T>(path, "invalid_response");
        }
        catch (HttpRequestException)
        {
            return Fail<T>(path, "unreachable");
        }
        catch (BrokenCircuitException)
        {
            return Fail<T>(path, "circuit_open");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Fail<T>(path, "timeout");
        }
    }

    private static async Task<string> ReadErrorCodeAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var fallback = $"http_{(int)response.StatusCode}";
        try
        {
            var body = await response.Content.ReadFromJsonAsync<ErrorBody>(cancellationToken);
            return string.IsNullOrWhiteSpace(body?.Code) ? fallback : body.Code;
        }
        catch (JsonException)
        {
            return fallback;
        }
    }

    private Result<T> Fail<T>(string path, string code)
    {
        LogFailure(path, code);
        return Error.Unavailable(code, "The AI service call failed.");
    }

    // Path and code only: prompt and response content is never logged.
    [LoggerMessage(Level = LogLevel.Warning, Message = "AI service call to {Path} failed: {Code}")]
    private partial void LogFailure(string path, string code);

    private sealed record ErrorBody(string? Code);

    private sealed record EmbeddingRequest(string Model, IReadOnlyList<string> Texts);

    private sealed record EmbeddingResponse(string Model, float[][] Vectors);
}
