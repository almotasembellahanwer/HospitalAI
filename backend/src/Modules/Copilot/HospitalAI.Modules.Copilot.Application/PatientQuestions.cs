using System.Globalization;
using System.Text.RegularExpressions;
using FluentValidation;
using HospitalAI.Modules.Clinical.Contracts;
using HospitalAI.Modules.Copilot.Domain;
using HospitalAI.Shared.Kernel;

namespace HospitalAI.Modules.Copilot.Application;

public sealed record EnqueuePatientQuestionCommand(Guid PatientId, Guid UserId, string Question, string? IdempotencyKey)
    : ICommand<Guid>;

internal sealed class EnqueuePatientQuestionCommandValidator : AbstractValidator<EnqueuePatientQuestionCommand>
{
    private const int QuestionMaxLength = 500;

    public EnqueuePatientQuestionCommandValidator()
    {
        RuleFor(c => c.Question).NotEmpty().MaximumLength(QuestionMaxLength);
        RuleFor(c => c.IdempotencyKey).MaximumLength(AiJobLimits.IdempotencyKeyMaxLength);
    }
}

internal sealed class EnqueuePatientQuestionCommandHandler(AiCallRunner runner, IClinicalModule clinical, IAiJobStore jobs)
    : ICommandHandler<EnqueuePatientQuestionCommand, Guid>
{
    public async Task<Result<Guid>> Handle(EnqueuePatientQuestionCommand command, CancellationToken cancellationToken)
    {
        var context = await runner.GetContextAsync(command.UserId, command.PatientId, cancellationToken);
        if (!context.IsSuccess)
        {
            return context.Error!;
        }

        var request = new AiJobRequest(
            command.UserId, AiOperation.Question, command.PatientId, Question: command.Question);
        var visitIds = await clinical.GetSignedVisitIdsAsync(command.PatientId, cancellationToken);
        return visitIds.Count == 0
            ? await jobs.AddCompletedAsync(request, command.IdempotencyKey, AiJobResult.ToJson(PatientAnswerDto.NoVisits))
            : await jobs.EnqueueAsync(request, command.IdempotencyKey);
    }
}

public sealed record AnswerPatientQuestionQuery(Guid PatientId, Guid UserId, string Question) : IQuery<PatientAnswerDto>;

public sealed record AnswerSourceDto(int Number, Guid VisitId, DateOnly Date, string Section, string Text);

public sealed record PatientAnswerDto(
    string? Answer, int VisitsSearched, string? Model, IReadOnlyList<AnswerSourceDto> Sources)
{
    public static readonly PatientAnswerDto NoVisits = new(null, 0, null, []);
}

internal sealed partial class AnswerPatientQuestionQueryHandler(
    AiCallRunner runner,
    IClinicalModule clinical,
    VisitIndexer indexer,
    IPassageIndex index,
    IEmbeddingClient embeddings,
    EmbeddingSettings embedding,
    IAiClient ai)
    : IQueryHandler<AnswerPatientQuestionQuery, PatientAnswerDto>
{
    private static readonly Error InvalidResponse =
        Error.Unavailable("invalid_response", "The AI service call failed.");

    public async Task<Result<PatientAnswerDto>> Handle(AnswerPatientQuestionQuery query, CancellationToken cancellationToken)
    {
        var context = await runner.GetContextAsync(query.UserId, query.PatientId, cancellationToken);
        if (!context.IsSuccess)
        {
            return context.Error!;
        }

        var visitIds = await clinical.GetSignedVisitIdsAsync(query.PatientId, cancellationToken);
        return visitIds.Count == 0
            ? PatientAnswerDto.NoVisits
            : await runner.RunAsync(
                AiOperation.Question,
                query.UserId,
                query.PatientId,
                context.Value,
                token => AnswerAsync(query, context.Value, visitIds, token),
                cancellationToken);
    }

    private async Task<Result<PatientAnswerDto>> AnswerAsync(
        AnswerPatientQuestionQuery query,
        AiCallContext context,
        IReadOnlyList<Guid> visitIds,
        CancellationToken cancellationToken)
    {
        var indexed = await index.GetIndexedVisitIdsAsync(visitIds, embedding.Model, cancellationToken);
        foreach (var visitId in visitIds.Where(id => !indexed.Contains(id)))
        {
            var saved = await indexer.IndexAsync(query.PatientId, visitId, cancellationToken);
            if (!saved.IsSuccess)
            {
                return saved.Error!;
            }
        }

        var vectors = await embeddings.EmbedAsync([query.Question], cancellationToken);
        if (!vectors.IsSuccess)
        {
            return vectors.Error!;
        }

        var passages = await FindPassagesAsync(query.PatientId, visitIds[0], vectors.Value[0], cancellationToken);
        var reply = await ai.AnswerAsync(
            new AiQuestionRequest(
                context.Provider,
                context.Model,
                context.Language,
                context.Patient,
                query.Question,
                [.. passages.Select(p => new AiPassage(p.Number, p.Date, p.Section, p.Text))]),
            cancellationToken);
        if (!reply.IsSuccess)
        {
            return reply.Error!;
        }

        if (!reply.Value.Answered)
        {
            return new PatientAnswerDto(null, visitIds.Count, context.Model, []);
        }

        return CitedSources(reply.Value.Answer, passages) is { } sources
            ? new PatientAnswerDto(reply.Value.Answer, visitIds.Count, context.Model, sources)
            : InvalidResponse;
    }

    private async Task<IReadOnlyList<AnswerSourceDto>> FindPassagesAsync(
        Guid patientId, Guid newestVisitId, float[] question, CancellationToken cancellationToken)
    {
        var closest = await index.FindClosestAsync(patientId, embedding.Model, question, cancellationToken);
        var visits = (await clinical.GetSignedVisitsAsync(
                patientId, [.. closest.Select(p => p.VisitId).Append(newestVisitId).Distinct()], cancellationToken))
            .ToDictionary(v => v.Id);
        var newest = visits[newestVisitId];

        return [.. closest
            .Append(FirstPassage(newest, VisitSection.Assessment, newest.Assessment))
            .Append(FirstPassage(newest, VisitSection.Plan, newest.Plan))
            .Distinct()
            .Select((passage, position) => ToSource(position + 1, visits[passage.VisitId], passage))];
    }

    private static PassageLocation FirstPassage(SignedVisitTextDto visit, VisitSection section, string text)
    {
        var first = PassageSplitter.Split(text)[0];
        return new PassageLocation(visit.Id, section, first.Start, first.Length);
    }

    private static AnswerSourceDto ToSource(int number, SignedVisitTextDto visit, PassageLocation passage)
    {
        var text = passage.Section switch
        {
            VisitSection.Subjective => visit.Subjective,
            VisitSection.Objective => visit.Objective,
            VisitSection.Assessment => visit.Assessment,
            VisitSection.Plan => visit.Plan,
            _ => throw new InvalidOperationException($"Unknown visit section {passage.Section}."),
        };
        return new AnswerSourceDto(
            number, visit.Id, visit.Date, passage.Section.ToString(), text.Substring(passage.Start, passage.Length));
    }

    private static IReadOnlyList<AnswerSourceDto>? CitedSources(string? answer, IReadOnlyList<AnswerSourceDto> passages)
    {
        var cited = new SortedSet<int>();
        foreach (var marker in Marker().EnumerateMatches(answer))
        {
            var digits = answer.AsSpan(marker.Index + 1, marker.Length - 2);
            if (!int.TryParse(digits, CultureInfo.InvariantCulture, out var number) || number < 1 || number > passages.Count)
            {
                return null;
            }

            cited.Add(number);
        }

        return cited.Count == 0 ? null : [.. cited.Select(number => passages[number - 1])];
    }

    [GeneratedRegex(@"\[[0-9]+\]")]
    private static partial Regex Marker();
}
