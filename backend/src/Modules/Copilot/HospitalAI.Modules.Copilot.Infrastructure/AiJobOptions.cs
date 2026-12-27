using Microsoft.Extensions.Configuration;

namespace HospitalAI.Modules.Copilot.Infrastructure;

public sealed record AiJobOptions
{
    public bool RunWorker { get; init; } = true;
    public int MaxParallel { get; init; } = 1;
    public int MaxAttempts { get; init; } = 2;
    public int MaxUnfinishedPerUser { get; init; } = 5;
    public string KeyPrefix { get; init; } = "ai-jobs";
    public TimeSpan Lease { get; init; } = TimeSpan.FromSeconds(60);
    public TimeSpan PollInterval { get; init; } = TimeSpan.FromMilliseconds(500);
    public TimeSpan PendingTtl { get; init; } = TimeSpan.FromHours(1);
    public TimeSpan ResultTtl { get; init; } = TimeSpan.FromMinutes(15);

    public static AiJobOptions From(IConfiguration configuration)
    {
        var options = configuration.GetSection("AiJobs").Get<AiJobOptions>() ?? new AiJobOptions();
        return options is { MaxParallel: >= 1, MaxAttempts: >= 1, MaxUnfinishedPerUser: >= 1 }
            ? options
            : throw new InvalidOperationException("AiJobs:MaxParallel, MaxAttempts and MaxUnfinishedPerUser must be at least 1.");
    }
}
