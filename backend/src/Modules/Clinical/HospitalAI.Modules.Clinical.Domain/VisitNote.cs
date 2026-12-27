using HospitalAI.Shared.Kernel;

namespace HospitalAI.Modules.Clinical.Domain;

public sealed record SoapText(string Subjective, string Objective, string Assessment, string Plan);

public sealed class VisitNote : Entity
{
    public const int TextMaxLength = 8000;
    public const int AiModelMaxLength = 100;

    private VisitNote()
    {
    }

    public Guid PatientId { get; private set; }
    public Guid DoctorId { get; private set; }
    public string RawNotes { get; private set; } = string.Empty;
    public string Subjective { get; private set; } = string.Empty;
    public string Objective { get; private set; } = string.Empty;
    public string Assessment { get; private set; } = string.Empty;
    public string Plan { get; private set; } = string.Empty;
    public VisitStatus Status { get; private set; }
    public bool AiDrafted { get; private set; }
    public string? AiModel { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? SignedAt { get; private set; }

    /// <summary>Changes on every save (Postgres <c>xmin</c>), so a stale edit is detected.</summary>
    public uint Version { get; private set; }

    public static VisitNote Create(Guid patientId, Guid doctorId, string rawNotes, DateTimeOffset createdAt) =>
        new()
        {
            PatientId = patientId,
            DoctorId = doctorId,
            RawNotes = rawNotes,
            CreatedAt = createdAt,
        };

    /// <param name="aiModel">The model that drafted the SOAP text, or null when no new AI draft is being saved.</param>
    public Result Update(string rawNotes, SoapText soap, string? aiModel)
    {
        if (Status == VisitStatus.Signed)
        {
            return VisitErrors.AlreadySigned;
        }

        RawNotes = rawNotes;
        Subjective = soap.Subjective;
        Objective = soap.Objective;
        Assessment = soap.Assessment;
        Plan = soap.Plan;
        if (aiModel is not null)
        {
            AiDrafted = true;
            AiModel = aiModel;
        }

        return Result.Success();
    }

    public Result Sign(DateTimeOffset now)
    {
        if (Status == VisitStatus.Signed)
        {
            return VisitErrors.AlreadySigned;
        }

        if (new[] { Subjective, Objective, Assessment, Plan }.Any(string.IsNullOrWhiteSpace))
        {
            return VisitErrors.Incomplete;
        }

        Status = VisitStatus.Signed;
        SignedAt = now;
        return Result.Success();
    }
}
