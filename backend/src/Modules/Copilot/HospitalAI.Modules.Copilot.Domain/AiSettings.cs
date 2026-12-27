using HospitalAI.Shared.Kernel;

namespace HospitalAI.Modules.Copilot.Domain;

/// <summary>The active provider and model. There is exactly one row, created by the migration.</summary>
public sealed class AiSettings : Entity
{
    public const int NameMaxLength = 100;
    public const string DefaultProvider = "ollama";
    public const string DefaultModel = "qwen2.5:7b";
    public static readonly Guid SingletonId = new("0193a000-0000-7000-8000-000000000001");

    private AiSettings()
    {
    }

    public string Provider { get; private set; } = DefaultProvider;
    public string Model { get; private set; } = DefaultModel;
    public Guid? UpdatedById { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public void Change(string provider, string model, Guid updatedById, DateTimeOffset now)
    {
        Provider = provider;
        Model = model;
        UpdatedById = updatedById;
        UpdatedAt = now;
    }
}
