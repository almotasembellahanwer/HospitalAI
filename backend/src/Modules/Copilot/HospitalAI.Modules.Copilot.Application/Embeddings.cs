using HospitalAI.Shared.Kernel;

namespace HospitalAI.Modules.Copilot.Application;

public sealed record EmbeddingSettings(string Model)
{
    public const int Dimensions = 1024;
}

public interface IEmbeddingClient
{
    const int BatchSize = 16;

    Task<Result<IReadOnlyList<float[]>>> EmbedAsync(IReadOnlyList<string> texts, CancellationToken cancellationToken);
}
