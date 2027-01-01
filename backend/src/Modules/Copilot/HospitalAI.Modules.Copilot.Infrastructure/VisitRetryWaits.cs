namespace HospitalAI.Modules.Copilot.Infrastructure;

public sealed class VisitRetryWaits(TimeProvider time)
{
    private static readonly TimeSpan First = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan Longest = TimeSpan.FromHours(1);

    private readonly Dictionary<Guid, (DateTimeOffset Until, TimeSpan Length)> _waits = [];

    public bool IsWaiting(Guid visitId) =>
        _waits.TryGetValue(visitId, out var wait) && time.GetUtcNow() < wait.Until;

    public void Failed(Guid visitId)
    {
        var length = _waits.TryGetValue(visitId, out var last)
            ? TimeSpan.FromTicks(Math.Min(last.Length.Ticks * 2, Longest.Ticks))
            : First;
        _waits[visitId] = (time.GetUtcNow() + length, length);
    }

    public void Succeeded(Guid visitId) => _waits.Remove(visitId);
}
