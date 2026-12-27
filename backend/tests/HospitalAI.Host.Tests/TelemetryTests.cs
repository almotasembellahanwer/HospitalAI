using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using OpenTelemetry;
using OpenTelemetry.Trace;

namespace HospitalAI.Host.Tests;

public sealed class TelemetryTests(RateLimitFixture fixture) : IClassFixture<RateLimitFixture>
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;
    private static readonly string[] Allergies = ["Marzipan"];
    private static readonly string[] Private =
        ["Zebediah", "Quillfeather", "Marzipan", "1971", "doctor@hospital.local", RateLimitingTests.Password];

    [Fact]
    public async Task Traces_show_requests_and_queries_but_no_patient_or_user_details()
    {
        var recorded = new Recorder();
        await using var host = fixture.CreateHost(fixture.NewRedis()).WithWebHostBuilder(builder =>
        {
            builder.UseSetting("OTEL_EXPORTER_OTLP_ENDPOINT", "http://127.0.0.1:1");
            builder.ConfigureTestServices(services =>
                services.ConfigureOpenTelemetryTracerProvider(tracing => tracing.AddProcessor(recorded)));
        });
        using var client = host.CreateClient();
        await PostAsync(client, "/api/auth/login", new { email = "doctor@hospital.local", password = RateLimitingTests.Password });
        await PostAsync(client, "/api/patients", new
        {
            firstName = "Zebediah",
            lastName = "Quillfeather",
            dateOfBirth = "1971-02-03",
            sex = "Male",
            allergies = Allergies,
            chronicConditions = Array.Empty<string>(),
        });
        var found = await client.GetStringAsync(new Uri("/api/patients?search=Quillfeather", UriKind.Relative), Ct);
        await client.GetStringAsync(new Uri("/health", UriKind.Relative), Ct);
        Assert.Contains("Quillfeather", found, StringComparison.Ordinal);

        var spans = await recorded.UntilAsync(text => text.Contains("GET api/patients", StringComparison.Ordinal), Ct);
        var everything = string.Join('\n', spans);
        Assert.Contains("Npgsql", everything, StringComparison.Ordinal);
        Assert.Contains("SELECT", everything, StringComparison.Ordinal);
        Assert.DoesNotContain("/health", everything, StringComparison.Ordinal);
        foreach (var secret in Private)
        {
            Assert.DoesNotContain(secret, everything, StringComparison.OrdinalIgnoreCase);
        }
    }

    private static async Task PostAsync(HttpClient client, string path, object body) =>
        (await client.PostAsJsonAsync(new Uri(path, UriKind.Relative), body, Ct)).EnsureSuccessStatusCode();

    private sealed class Recorder : BaseProcessor<Activity>
    {
        private readonly ConcurrentQueue<string> _spans = new();

        public override void OnEnd(Activity data)
        {
            var tags = data.TagObjects.Concat(data.Events.SelectMany(e => e.Tags)).Select(tag => $"{tag.Key}={tag.Value}");
            _spans.Enqueue($"{data.Source.Name} {data.DisplayName} {data.StatusDescription} {string.Join(' ', tags)}");
        }

        public async Task<string[]> UntilAsync(Predicate<string> seen, CancellationToken cancellationToken)
        {
            for (var i = 0; i < 100 && !_spans.Any(span => seen(span)); i++)
            {
                await Task.Delay(50, cancellationToken);
            }

            Assert.Contains(_spans, seen);
            return [.. _spans];
        }
    }
}
