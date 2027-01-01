using HospitalAI.Shared.Kernel;

namespace HospitalAI.Modules.Copilot.Application;

/// <summary>
/// The AI service. A failed result carries the specific reason as its error code.
/// Requests hold no direct patient identifiers.
/// </summary>
public interface IAiClient
{
    Task<Result<IReadOnlyList<AiProviderDto>>> GetProvidersAsync(CancellationToken cancellationToken);

    Task<Result<AiSoapDraft>> DraftSoapAsync(AiSoapDraftRequest request, CancellationToken cancellationToken);

    Task<Result<AiSummary>> SummarizeAsync(AiSummaryRequest request, CancellationToken cancellationToken);

    Task<Result<AiAnswer>> AnswerAsync(AiQuestionRequest request, CancellationToken cancellationToken);
}

public sealed record AiProviderDto(string Provider, bool Available, IReadOnlyList<string> Models);

public sealed record AiPatientContext(
    int AgeYears, string Sex, IReadOnlyList<string> Allergies, IReadOnlyList<string> ChronicConditions);

public sealed record AiSoapDraftRequest(
    string Provider, string Model, string Language, AiPatientContext Patient, string RawNotes);

public sealed record AiSoapDraft(string Subjective, string Objective, string Assessment, string Plan);

public sealed record AiVisit(DateOnly Date, string Assessment, string Plan);

public sealed record AiSummaryRequest(
    string Provider, string Model, string Language, AiPatientContext Patient, IReadOnlyList<AiVisit> Visits);

public sealed record AiSummary(string Summary, int VisitsUsed);

public sealed record AiPassage(int Number, DateOnly Date, string Section, string Text);

public sealed record AiQuestionRequest(
    string Provider,
    string Model,
    string Language,
    AiPatientContext Patient,
    string Question,
    IReadOnlyList<AiPassage> Passages);

public sealed record AiAnswer(bool Answered, string? Answer);
