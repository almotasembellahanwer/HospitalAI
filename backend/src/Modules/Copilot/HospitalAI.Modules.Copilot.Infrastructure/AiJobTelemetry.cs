using System.Diagnostics;
using System.Diagnostics.Metrics;
using HospitalAI.Modules.Copilot.Application;

namespace HospitalAI.Modules.Copilot.Infrastructure;

internal sealed class AiJobTelemetry : IDisposable
{
    public const string SourceName = "HospitalAI.Copilot";
    private const string OperationTag = "ai.operation";
    private const string OutcomeTag = "ai.outcome";

    private static readonly ActivitySource Source = new(SourceName);
    private static readonly Meter Meter = new(SourceName);
    private static readonly Histogram<double> Duration = Meter.CreateHistogram(
        "ai.job.duration",
        "s",
        "How long a worker spent on an AI job",
        advice: new InstrumentAdvice<double> { HistogramBucketBoundaries = [0.1, 1, 5, 15, 30, 60, 120, 240, 480, 640] });

    private readonly long _started = Stopwatch.GetTimestamp();
    private readonly string _operation;
    private readonly Activity? _activity;

    public AiJobTelemetry(AiJobLease lease)
    {
        _operation = lease.Request.Operation.ToString();
        ActivityContext.TryParse(lease.TraceParent, null, out var parent);
        _activity = Source.StartActivity("ai.job", ActivityKind.Consumer, parent);
        _activity?.SetTag("ai.job.id", lease.JobId);
        _activity?.SetTag("ai.job.attempt", lease.Attempt);
        _activity?.SetTag(OperationTag, _operation);
    }

    public string Outcome { get; set; } = "interrupted";

    public void Dispose()
    {
        Duration.Record(
            Stopwatch.GetElapsedTime(_started).TotalSeconds,
            new KeyValuePair<string, object?>(OperationTag, _operation),
            new KeyValuePair<string, object?>(OutcomeTag, Outcome));
        _activity?.SetTag(OutcomeTag, Outcome);
        if (Outcome == AiJobStatus.Failed.ToString())
        {
            _activity?.SetStatus(ActivityStatusCode.Error);
        }

        _activity?.Dispose();
    }
}
