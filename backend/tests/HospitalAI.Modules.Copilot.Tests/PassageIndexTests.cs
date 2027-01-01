using HospitalAI.Modules.Copilot.Application;
using Microsoft.Extensions.DependencyInjection;

namespace HospitalAI.Modules.Copilot.Tests;

public sealed class PassageIndexTests(CopilotFixture api) : IClassFixture<CopilotFixture>
{
    private const string Model = "bge-m3";
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_8_closest_passages_of_one_patient_and_model_come_by_cosine_distance()
    {
        var patient = Guid.NewGuid();
        var visit = Guid.NewGuid();
        var passages = Enumerable.Range(0, 10)
            .Select(i => new EmbeddedPassage(VisitSection.Plan, i * 10, 10, Vector(10, 10 * i)))
            .Reverse()
            .ToList();
        await WithIndexAsync(i => i.SaveVisitAsync(patient, visit, Model, passages, Ct));
        await SaveAsync(Guid.NewGuid(), Guid.NewGuid(), Model, Vector(1, 0));
        await SaveAsync(patient, Guid.NewGuid(), "another-model", Vector(1, 0));

        var closest = await WithIndexAsync(i => i.FindClosestAsync(patient, Model, Vector(1, 0), Ct));

        Assert.Equal(
            Enumerable.Range(0, 8).Select(i => new PassageLocation(visit, VisitSection.Plan, i * 10, 10)),
            closest);
    }

    [Fact]
    public async Task A_visit_is_indexed_only_for_the_model_it_was_saved_with()
    {
        var saved = Guid.NewGuid();
        var notSaved = Guid.NewGuid();
        await SaveAsync(Guid.NewGuid(), saved, Model, Vector(1, 0));

        var same = await WithIndexAsync(i => i.GetIndexedVisitIdsAsync([saved, notSaved], Model, Ct));
        var changed = await WithIndexAsync(i => i.GetIndexedVisitIdsAsync([saved, notSaved], "another-model", Ct));

        Assert.Equal([saved], same);
        Assert.Empty(changed);
    }

    [Fact]
    public async Task Saving_a_visit_again_keeps_the_first_rows_and_does_not_fail()
    {
        var patient = Guid.NewGuid();
        var visit = Guid.NewGuid();

        await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => SaveAsync(patient, visit, Model, Vector(1, 0))));
        await SaveAsync(patient, visit, Model, Vector(0, 1));

        var closest = await WithIndexAsync(i => i.FindClosestAsync(patient, Model, Vector(1, 0), Ct));
        Assert.Equal([new PassageLocation(visit, VisitSection.Assessment, 0, 5)], closest);
    }

    [Fact]
    public async Task A_visit_is_saved_in_full_or_not_at_all()
    {
        var patient = Guid.NewGuid();
        var visit = Guid.NewGuid();
        List<EmbeddedPassage> passages =
        [
            new(VisitSection.Subjective, 0, 5, Vector(1, 0)),
            new(VisitSection.Objective, 0, 5, [1f]),
        ];

        await Assert.ThrowsAnyAsync<Exception>(() => WithIndexAsync(i => i.SaveVisitAsync(patient, visit, Model, passages, Ct)));

        Assert.Empty(await WithIndexAsync(i => i.GetIndexedVisitIdsAsync([visit], Model, Ct)));
    }

    private static float[] Vector(float x, float y)
    {
        var vector = new float[1024];
        vector[0] = x;
        vector[1] = y;
        return vector;
    }

    private Task SaveAsync(Guid patient, Guid visit, string model, float[] vector) =>
        WithIndexAsync(i => i.SaveVisitAsync(patient, visit, model, [new(VisitSection.Assessment, 0, 5, vector)], Ct));

    private async Task<T> WithIndexAsync<T>(Func<IPassageIndex, Task<T>> action)
    {
        await using var scope = api.Factory.Services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<IPassageIndex>());
    }

    private async Task WithIndexAsync(Func<IPassageIndex, Task> action)
    {
        await using var scope = api.Factory.Services.CreateAsyncScope();
        await action(scope.ServiceProvider.GetRequiredService<IPassageIndex>());
    }
}
