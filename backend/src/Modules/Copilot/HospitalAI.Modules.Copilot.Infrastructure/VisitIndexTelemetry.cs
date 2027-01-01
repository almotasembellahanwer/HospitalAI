using System.Diagnostics.Metrics;

namespace HospitalAI.Modules.Copilot.Infrastructure;

internal static class VisitIndexTelemetry
{
    private const string OutcomeTag = "ai.outcome";

    private static readonly Meter Meter = new(AiJobTelemetry.SourceName);
    private static readonly Counter<long> Visits = Meter.CreateCounter<long>(
        "ai.index.visits", "{visit}", "Visits the background indexing tried");
    private static readonly Histogram<double> Duration = Meter.CreateHistogram(
        "ai.index.duration",
        "s",
        "How long the background indexing spent on a visit",
        advice: new InstrumentAdvice<double> { HistogramBucketBoundaries = [0.1, 1, 5, 15, 30, 60, 120, 240, 480, 640] });

    public static void Record(TimeSpan duration, bool failed)
    {
        var outcome = new KeyValuePair<string, object?>(OutcomeTag, failed ? "Failed" : "Completed");
        Visits.Add(1, outcome);
        Duration.Record(duration.TotalSeconds, outcome);
    }
}
