using HospitalAI.Modules.Clinical.Contracts;
using HospitalAI.Shared.Kernel;

namespace HospitalAI.Modules.Copilot.Application;

public sealed class VisitIndexer(
    IClinicalModule clinical,
    IEmbeddingClient embeddings,
    IPassageIndex index,
    EmbeddingSettings settings)
{
    public Task<Result> IndexAsync(Guid patientId, Guid visitId, CancellationToken cancellationToken) =>
        IndexAsync(patientId, visitId, () => Task.CompletedTask, cancellationToken);

    public async Task<Result> IndexAsync(
        Guid patientId, Guid visitId, Func<Task> beforeSave, CancellationToken cancellationToken)
    {
        var visits = await clinical.GetSignedVisitsAsync(patientId, [visitId], cancellationToken);
        if (visits.Count == 0)
        {
            return Result.Success();
        }

        var passages = Split(visits[0]).ToList();
        var embedded = new List<EmbeddedPassage>(passages.Count);
        foreach (var batch in passages.Chunk(IEmbeddingClient.BatchSize))
        {
            var vectors = await embeddings.EmbedAsync([.. batch.Select(p => p.Text)], cancellationToken);
            if (!vectors.IsSuccess)
            {
                return vectors.Error!;
            }

            embedded.AddRange(batch.Zip(vectors.Value, (p, v) => new EmbeddedPassage(p.Section, p.Span.Start, p.Span.Length, v)));
        }

        await beforeSave();
        await index.SaveVisitAsync(patientId, visitId, settings.Model, embedded, cancellationToken);
        return Result.Success();
    }

    private static IEnumerable<(VisitSection Section, PassageSpan Span, string Text)> Split(SignedVisitTextDto visit) =>
        from section in new[]
        {
            (Name: VisitSection.Subjective, Text: visit.Subjective),
            (Name: VisitSection.Objective, Text: visit.Objective),
            (Name: VisitSection.Assessment, Text: visit.Assessment),
            (Name: VisitSection.Plan, Text: visit.Plan),
        }
        from span in PassageSplitter.Split(section.Text)
        select (section.Name, span, section.Text.Substring(span.Start, span.Length));
}
