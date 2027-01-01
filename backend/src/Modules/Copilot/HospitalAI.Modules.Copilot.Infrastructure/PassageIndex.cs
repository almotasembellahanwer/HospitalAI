using HospitalAI.Modules.Copilot.Application;
using Microsoft.EntityFrameworkCore;
using Pgvector;
using Pgvector.EntityFrameworkCore;

namespace HospitalAI.Modules.Copilot.Infrastructure;

internal sealed class PassageIndex(CopilotDbContext db) : IPassageIndex
{
    public async Task<IReadOnlySet<Guid>> GetIndexedVisitIdsAsync(
        IReadOnlyCollection<Guid> visitIds, string model, CancellationToken cancellationToken) =>
        await db.Set<VisitPassage>()
            .AsNoTracking()
            .Where(p => visitIds.Contains(p.VisitId) && p.EmbeddingModel == model)
            .Select(p => p.VisitId)
            .Distinct()
            .ToHashSetAsync(cancellationToken);

    public async Task SaveVisitAsync(
        Guid patientId, Guid visitId, string model, IReadOnlyList<EmbeddedPassage> passages, CancellationToken cancellationToken)
    {
        var sections = passages.Select(p => p.Section.ToString()).ToArray();
        var starts = passages.Select(p => p.Start).ToArray();
        var lengths = passages.Select(p => p.Length).ToArray();
        var vectors = passages.Select(p => new Vector(p.Vector).ToString()).ToArray();

        await db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO copilot."VisitPassages" ("PatientId", "VisitId", "Section", "Start", "Length", "EmbeddingModel", "Embedding")
            SELECT {patientId}, {visitId}, p.section, p.start, p.length, {model}, p.embedding::vector
            FROM unnest({sections}, {starts}, {lengths}, {vectors}) AS p(section, start, length, embedding)
            ON CONFLICT DO NOTHING
            """,
            cancellationToken);
    }

    public async Task<IReadOnlyList<PassageLocation>> FindClosestAsync(
        Guid patientId, string model, float[] vector, CancellationToken cancellationToken)
    {
        var query = new Vector(vector);
        return await db.Set<VisitPassage>()
            .AsNoTracking()
            .Where(p => p.PatientId == patientId && p.EmbeddingModel == model)
            .OrderBy(p => p.Embedding.CosineDistance(query))
            .Take(IPassageIndex.ClosestCount)
            .Select(p => new PassageLocation(p.VisitId, p.Section, p.Start, p.Length))
            .ToListAsync(cancellationToken);
    }
}
