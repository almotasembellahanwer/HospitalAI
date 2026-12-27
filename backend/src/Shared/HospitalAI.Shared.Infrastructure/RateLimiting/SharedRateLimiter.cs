using System.Diagnostics.CodeAnalysis;
using System.Threading.RateLimiting;

namespace HospitalAI.Shared.Infrastructure.RateLimiting;

internal sealed class SharedRateLimiter(RequestLimiter limiter, string key, RequestLimit limit) : RateLimiter
{
    private static readonly Lease Allowed = new(null);
    private static readonly Lease AskRedis = new(TimeSpan.Zero);
    private long _lastUsed = TimeProvider.System.GetTimestamp();

    public override TimeSpan? IdleDuration => TimeProvider.System.GetElapsedTime(Volatile.Read(ref _lastUsed));

    public override RateLimiterStatistics? GetStatistics() => null;

    protected override RateLimitLease AttemptAcquireCore(int permitCount) => AskRedis;

    protected override async ValueTask<RateLimitLease> AcquireAsyncCore(int permitCount, CancellationToken cancellationToken)
    {
        Volatile.Write(ref _lastUsed, TimeProvider.System.GetTimestamp());
        return await limiter.TakeAsync(key, limit) is { } wait ? new Lease(wait) : Allowed;
    }

    private sealed class Lease(TimeSpan? retryAfter) : RateLimitLease
    {
        public override bool IsAcquired => retryAfter is null;

        public override IEnumerable<string> MetadataNames => retryAfter is null ? [] : [MetadataName.RetryAfter.Name];

        public override bool TryGetMetadata(string metadataName, [NotNullWhen(true)] out object? metadata)
        {
            metadata = metadataName == MetadataName.RetryAfter.Name ? retryAfter : null;
            return metadata is not null;
        }
    }
}
