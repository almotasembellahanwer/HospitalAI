using Microsoft.Extensions.Configuration;

namespace HospitalAI.Modules.Copilot.Infrastructure;

public sealed record VisitIndexOptions
{
    private const string Section = "VisitIndexing";

    public bool Enabled { get; init; } = true;
    public TimeSpan Interval { get; init; } = TimeSpan.FromSeconds(30);
    public TimeSpan LockDuration { get; init; } = TimeSpan.FromMinutes(1);
    public string KeyPrefix { get; init; } = "visit-index";
    public int PageSize { get; init; } = 100;

    public static VisitIndexOptions From(IConfiguration configuration)
    {
        var options = configuration.GetSection(Section).Get<VisitIndexOptions>() ?? new VisitIndexOptions();
        if (options.Interval <= TimeSpan.Zero)
        {
            throw new InvalidOperationException($"{Section}:{nameof(Interval)} must be greater than zero.");
        }

        if (options.LockDuration <= TimeSpan.Zero)
        {
            throw new InvalidOperationException($"{Section}:{nameof(LockDuration)} must be greater than zero.");
        }

        return options.PageSize >= 1
            ? options
            : throw new InvalidOperationException($"{Section}:{nameof(PageSize)} must be at least 1.");
    }
}
