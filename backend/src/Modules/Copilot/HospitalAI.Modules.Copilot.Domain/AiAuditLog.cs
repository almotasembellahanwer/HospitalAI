using HospitalAI.Shared.Kernel;

namespace HospitalAI.Modules.Copilot.Domain;

public enum AiOperation
{
    Summary,
    SoapDraft,
    Question,
}

/// <summary>One AI call. Never holds prompt or response content.</summary>
public sealed class AiAuditLog : Entity
{
    public const int ErrorCodeMaxLength = 100;

    private AiAuditLog()
    {
    }

    public Guid UserId { get; private set; }
    public Guid PatientId { get; private set; }
    public AiOperation Operation { get; private set; }
    public string Provider { get; private set; } = string.Empty;
    public string Model { get; private set; } = string.Empty;
    public long LatencyMs { get; private set; }
    public bool Success { get; private set; }
    public string? ErrorCode { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    public static AiAuditLog Create(
        Guid userId,
        Guid patientId,
        AiOperation operation,
        string provider,
        string model,
        long latencyMs,
        string? errorCode,
        DateTimeOffset createdAt) =>
        new()
        {
            UserId = userId,
            PatientId = patientId,
            Operation = operation,
            Provider = provider,
            Model = model,
            LatencyMs = latencyMs,
            Success = errorCode is null,
            ErrorCode = errorCode is { Length: > ErrorCodeMaxLength } ? errorCode[..ErrorCodeMaxLength] : errorCode,
            CreatedAt = createdAt,
        };
}
