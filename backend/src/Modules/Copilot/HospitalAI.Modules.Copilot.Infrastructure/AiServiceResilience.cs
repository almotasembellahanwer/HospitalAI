using System.Net;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using Polly;

namespace HospitalAI.Modules.Copilot.Infrastructure;

internal sealed record AiServiceResilience
{
    public int Retries { get; init; } = 2;
    public TimeSpan RetryDelay { get; init; } = TimeSpan.FromSeconds(1);
    public int CircuitMinimumCalls { get; init; } = 5;
    public TimeSpan CircuitBreakDuration { get; init; } = TimeSpan.FromSeconds(30);

    public static void Add(IHttpClientBuilder client, IConfiguration configuration)
    {
        var settings = configuration.GetSection("AiService").Get<AiServiceResilience>() ?? new AiServiceResilience();
        client.AddResilienceHandler("ai-service", pipeline =>
        {
            pipeline.TimeProvider = TimeProvider.System;
            pipeline.AddRetry(new HttpRetryStrategyOptions
            {
                MaxRetryAttempts = settings.Retries,
                Delay = settings.RetryDelay,
                BackoffType = DelayBackoffType.Exponential,
                UseJitter = true,
                ShouldHandle = arguments => ValueTask.FromResult(IsTemporary(arguments.Outcome)),
            });
            pipeline.AddCircuitBreaker(new HttpCircuitBreakerStrategyOptions
            {
                FailureRatio = 0.5,
                MinimumThroughput = settings.CircuitMinimumCalls,
                SamplingDuration = TimeSpan.FromMinutes(2),
                BreakDuration = settings.CircuitBreakDuration,
                ShouldHandle = arguments => ValueTask.FromResult(IsTemporary(arguments.Outcome)),
            });
        });
    }

    private static bool IsTemporary(Outcome<HttpResponseMessage> outcome) =>
        outcome.Exception is HttpRequestException || outcome.Result?.StatusCode == HttpStatusCode.ServiceUnavailable;
}
