using HospitalAI.Modules.Copilot.Application;
using Pgvector;

namespace HospitalAI.Modules.Copilot.Infrastructure;

internal sealed class VisitPassage
{
    public const int Dimensions = 1024;
    public const int SectionMaxLength = 10;
    public const int ModelMaxLength = 100;

    public Guid PatientId { get; private set; }
    public Guid VisitId { get; private set; }
    public VisitSection Section { get; private set; }
    public int Start { get; private set; }
    public int Length { get; private set; }
    public string EmbeddingModel { get; private set; } = string.Empty;
    public Vector Embedding { get; private set; } = null!;
}
