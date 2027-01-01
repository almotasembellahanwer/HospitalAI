using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace HospitalAI.Modules.Copilot.Tests;

public sealed record SentRequest(string Path, string? ApiKey, string Body);

/// <summary>Stands in for the Python service at the HTTP level, so tests see the exact bytes that would be sent.</summary>
public sealed class StubAiService : HttpMessageHandler
{
    public const string ProvidersJson = """[{"provider":"unsloth","available":true,"models":["unsloth/Qwen3.5-4B-GGUF"]},{"provider":"ollama","available":true,"models":["qwen2.5:7b","other:1b"]}]""";
    public const string DraftJson = """{"subjective":"S","objective":"O","assessment":"A","plan":"P","provider":"unsloth","model":"m","latencyMs":5}""";
    public const string SummaryJson = """{"summary":"Known asthma.","visitsUsed":1,"provider":"unsloth","model":"m","latencyMs":5}""";

    public const string AnswerJson = """{"answered":true,"answer":"Yes [1].","provider":"unsloth","model":"m","latencyMs":5}""";

    public List<SentRequest> Sent { get; } = [];

    public Func<string, float[]>? VectorFor { get; set; }

    public Func<SentRequest, HttpResponseMessage?>? Respond { get; set; }

    /// <summary>Replaces the normal answer when set.</summary>
    public Func<CancellationToken, Task<HttpResponseMessage>>? Override { get; set; }

    public void Reset()
    {
        Sent.Clear();
        Override = null;
        VectorFor = null;
        Respond = null;
    }

    public static HttpResponseMessage Json(string json, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json") };

    public static float[] Vector(float first, float second = 0)
    {
        var vector = new float[1024];
        vector[0] = first;
        vector[1] = second;
        return vector;
    }

    public static HttpResponseMessage Embeddings(string requestBody, Func<string, float[]>? vectorFor = null)
    {
        using var request = JsonDocument.Parse(requestBody);
        return Json(JsonSerializer.Serialize(new
        {
            model = request.RootElement.GetProperty("model").GetString(),
            vectors = request.RootElement.GetProperty("texts").EnumerateArray().Select(text => vectorFor?.Invoke(text.GetString()!) ?? Vector(1)),
        }));
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var path = request.RequestUri!.AbsolutePath;
        var body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
        var sent = new SentRequest(path, request.Headers.GetValues("X-Api-Key").Single(), body);
        lock (Sent)
        {
            Sent.Add(sent);
        }

        if (Override is not null)
        {
            return await Override(cancellationToken);
        }

        if (Respond?.Invoke(sent) is { } response)
        {
            return response;
        }

        if (path == "/v1/embeddings")
        {
            return Embeddings(body, VectorFor);
        }

        return Json(path switch
        {
            "/v1/providers" => ProvidersJson,
            "/v1/notes/soap-draft" => DraftJson,
            "/v1/answers/patient-question" => AnswerJson,
            _ => SummaryJson,
        });
    }
}

public sealed class CopilotHostFactory(string connectionString, string redis, StubAiService ai, int circuitMinimumCalls = 100_000) : WebApplicationFactory<Program>
{
    public IReadOnlyDictionary<string, string> Settings { get; init; } = new Dictionary<string, string>();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("ConnectionStrings:Default", connectionString);
        builder.UseSetting("ConnectionStrings:Redis", redis);
        builder.UseSetting("RateLimits:PerUserPerMinute", "100000");
        builder.UseSetting("RateLimits:AiPerUserPerMinute", "100000");
        builder.UseSetting("AiJobs:PollInterval", "00:00:00.050");
        builder.UseSetting("Seed:AdminPassword", "Admin-Pass-1!");
        builder.UseSetting("Seed:DoctorPassword", "Doctor-Pass-1!");
        builder.UseSetting("AiService:ApiKey", "test-key");
        builder.UseSetting("AiService:RetryDelay", "00:00:00.001");
        builder.UseSetting("AiService:CircuitMinimumCalls", circuitMinimumCalls.ToString(System.Globalization.CultureInfo.InvariantCulture));
        builder.UseSetting("AiService:CircuitBreakDuration", "00:00:01");
        builder.UseSetting("VisitIndexing:Enabled", "false");
        foreach (var (key, value) in Settings)
        {
            builder.UseSetting(key, value);
        }

        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<TimeProvider>(new FixedTimeProvider(new DateTimeOffset(2026, 6, 15, 12, 0, 0, TimeSpan.Zero)));
            services.ConfigureHttpClientDefaults(http => http.ConfigurePrimaryHttpMessageHandler(() => ai));
        });
    }
}

public sealed class CopilotFixture : IAsyncLifetime
{
    private readonly PostgresFixture _postgres = new();
    private readonly RedisFixture _redis = new();

    public StubAiService Ai { get; } = new();
    public CopilotHostFactory Factory { get; private set; } = null!;
    public HttpClient Doctor { get; private set; } = null!;
    public HttpClient Admin { get; private set; } = null!;
    public HttpClient Anonymous { get; private set; } = null!;

    public async ValueTask InitializeAsync()
    {
        await Task.WhenAll(_postgres.InitializeAsync().AsTask(), _redis.InitializeAsync().AsTask());
        Factory = new CopilotHostFactory(await _postgres.CreateDatabaseAsync(), _redis.ConnectionString, Ai);
        Anonymous = Factory.CreateClient();
        Doctor = await LoggedIn("doctor@hospital.local", "Doctor-Pass-1!");
        Admin = await LoggedIn("admin@hospital.local", "Admin-Pass-1!");
    }

    public async Task<CopilotHostFactory> SeparateHostAsync(StubAiService ai, int circuitMinimumCalls) =>
        new(await _postgres.CreateDatabaseAsync(), $"{_redis.ConnectionString},defaultDatabase=1", ai, circuitMinimumCalls);

    public async ValueTask DisposeAsync()
    {
        Doctor.Dispose();
        Admin.Dispose();
        Anonymous.Dispose();
        await Factory.DisposeAsync();
        Ai.Dispose();
        await _redis.DisposeAsync();
        await _postgres.DisposeAsync();
    }

    private async Task<HttpClient> LoggedIn(string email, string password)
    {
        var client = Factory.CreateClient();
        var response = await client.PostAsJsonAsync(new Uri("/api/auth/login", UriKind.Relative), new { email, password });
        response.EnsureSuccessStatusCode();
        return client;
    }
}
