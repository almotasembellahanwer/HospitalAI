using HospitalAI.Modules.Copilot.Application;
using HospitalAI.Modules.Copilot.Domain;
using HospitalAI.Modules.Copilot.Infrastructure;
using StackExchange.Redis;

namespace HospitalAI.Modules.Copilot.Tests;

public sealed class RedisAiJobStoreTests(RedisFixture redis) : IClassFixture<RedisFixture>
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;
    private static readonly TimeSpan ShortLease = TimeSpan.FromMilliseconds(200);

    [Fact]
    public async Task Jobs_run_in_order_and_report_their_place()
    {
        var store = Store(RedisFixture.NewOptions());
        var ids = new List<Guid>();
        for (var i = 0; i < 3; i++)
        {
            ids.Add((await store.EnqueueAsync(NewRequest(), null)).Value);
        }

        Assert.Equal([1, 2, 3], await PositionsAsync(store, ids));

        var lease = await store.ClaimAsync();
        Assert.Equal(ids[0], lease!.JobId);
        Assert.Equal(AiJobStatus.Running, (await store.GetAsync(ids[0])).Value.Status);
        Assert.Equal([null, 1, 2], await PositionsAsync(store, ids));

        Assert.True(await store.CompleteAsync(lease, "{}"));
        var done = (await store.GetAsync(ids[0])).Value;
        Assert.Equal((AiJobStatus.Completed, "{}"), (done.Status, done.ResultJson));
        Assert.Equal(ids[1], (await store.ClaimAsync())!.JobId);
    }

    [Fact]
    public async Task The_parallel_limit_holds_across_instances()
    {
        var options = RedisFixture.NewOptions() with { MaxParallel = 3 };
        await using var second = await ConnectionMultiplexer.ConnectAsync(redis.ConnectionString);
        IAiJobStore[] instances = [Store(options), new RedisAiJobStore(second, options)];
        for (var i = 0; i < 20; i++)
        {
            await instances[0].EnqueueAsync(NewRequest(), null);
        }

        var claims = await Task.WhenAll(Enumerable.Range(0, 40).Select(i => instances[i % 2].ClaimAsync()));

        var leases = claims.OfType<AiJobLease>().ToList();
        Assert.Equal(3, leases.Select(l => l.JobId).Distinct().Count());
        Assert.Equal(3, leases.Count);

        await instances[1].CompleteAsync(leases[0], "{}");
        Assert.NotNull(await instances[0].ClaimAsync());
        Assert.Null(await instances[1].ClaimAsync());
    }

    [Fact]
    public async Task A_job_whose_worker_died_runs_again_first_and_the_old_worker_is_ignored()
    {
        var store = Store(RedisFixture.NewOptions() with { Lease = ShortLease });
        var first = (await store.EnqueueAsync(NewRequest(), null)).Value;
        await store.EnqueueAsync(NewRequest(), null);
        var dead = await store.ClaimAsync();

        await Task.Delay(ShortLease * 2, Ct);
        var retry = await store.ClaimAsync();

        Assert.Equal((first, 2), (retry!.JobId, retry.Attempt));
        Assert.False(await store.RenewAsync(dead!));
        Assert.False(await store.CompleteAsync(dead!, "\"old\""));
        Assert.True(await store.CompleteAsync(retry, "\"new\""));
        Assert.Equal("\"new\"", (await store.GetAsync(first)).Value.ResultJson);
    }

    [Fact]
    public async Task A_job_that_keeps_killing_workers_fails()
    {
        var store = Store(RedisFixture.NewOptions() with { Lease = ShortLease });
        var id = (await store.EnqueueAsync(NewRequest(), null)).Value;
        for (var i = 0; i < 2; i++)
        {
            Assert.NotNull(await store.ClaimAsync());
            await Task.Delay(ShortLease * 2, Ct);
        }

        Assert.Null(await store.ClaimAsync());

        var job = (await store.GetAsync(id)).Value;
        Assert.Equal((AiJobStatus.Failed, "ai_unavailable"), (job.Status, job.ErrorCode));
    }

    [Fact]
    public async Task Renewing_keeps_a_long_job_with_its_worker()
    {
        var lease = TimeSpan.FromSeconds(1);
        var store = Store(RedisFixture.NewOptions() with { Lease = lease });
        await store.EnqueueAsync(NewRequest(), null);
        var held = await store.ClaimAsync();

        for (var i = 0; i < 4; i++)
        {
            await Task.Delay(lease / 2, Ct);
            Assert.True(await store.RenewAsync(held!));
            Assert.Null(await store.ClaimAsync());
        }
    }

    [Fact]
    public async Task A_released_job_goes_back_to_the_front_without_using_an_attempt()
    {
        var store = Store(RedisFixture.NewOptions());
        var id = (await store.EnqueueAsync(NewRequest(), null)).Value;
        await store.EnqueueAsync(NewRequest(), null);

        Assert.True(await store.ReleaseAsync((await store.ClaimAsync())!));

        var again = await store.ClaimAsync();
        Assert.Equal((id, 1), (again!.JobId, again.Attempt));
    }

    [Fact]
    public async Task Repeating_a_request_with_its_key_gives_the_same_job()
    {
        var store = Store(RedisFixture.NewOptions());
        var request = NewRequest();

        var results = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => store.EnqueueAsync(request, "key")));

        var id = Assert.Single(results.Select(r => r.Value).Distinct());
        Assert.Equal(1, (await store.GetAsync(id)).Value.Position);
        Assert.NotNull(await store.ClaimAsync());
        Assert.Null(await store.ClaimAsync());
        Assert.Equal("ai_jobs.key_reused", (await store.EnqueueAsync(request with { TargetId = Guid.NewGuid() }, "key")).Error!.Code);
        Assert.NotEqual(id, (await store.EnqueueAsync(request with { UserId = Guid.NewGuid() }, "key")).Value);
    }

    [Fact]
    public async Task A_question_travels_with_its_job_and_counts_in_the_key_comparison()
    {
        var store = Store(RedisFixture.NewOptions());
        var request = NewRequest() with { Operation = AiOperation.Question, Question = "Since when?" };

        var id = (await store.EnqueueAsync(request, "key")).Value;

        Assert.Equal(request, (await store.GetAsync(id)).Value.Request);
        Assert.Equal(id, (await store.EnqueueAsync(request, "key")).Value);
        Assert.Equal("ai_jobs.key_reused", (await store.EnqueueAsync(request with { Question = "Why?" }, "key")).Error!.Code);
        Assert.Equal(request, (await store.ClaimAsync())!.Request);
    }

    [Fact]
    public async Task A_job_queued_before_the_upgrade_is_read_and_run()
    {
        var options = RedisFixture.NewOptions();
        var store = Store(options);
        var request = NewRequest();
        var id = Guid.NewGuid();
        var root = $"{{{options.KeyPrefix}}}:";
        var db = redis.Connection.GetDatabase();
        await db.HashSetAsync($"{root}job:{id}",
        [
            new("user", request.UserId.ToString()),
            new("operation", "Summary"),
            new("target", request.TargetId.ToString()),
            new("refresh", "0"),
            new("status", "Queued"),
            new("attempts", 0),
            new("seq", 1),
            new("trace", string.Empty),
        ]);
        await db.SortedSetAddAsync($"{root}queued", id.ToString(), 1);

        Assert.Equal(request, (await store.GetAsync(id)).Value.Request);
        var lease = await store.ClaimAsync();
        Assert.Equal((id, request), (lease!.JobId, lease.Request));
        Assert.True(await store.CompleteAsync(lease, "{}"));
    }

    [Fact]
    public async Task One_doctor_cannot_fill_the_queue()
    {
        var store = Store(RedisFixture.NewOptions() with { MaxUnfinishedPerUser = 3 });
        var request = NewRequest();
        var results = await Task.WhenAll(Enumerable.Range(0, 10).Select(i => store.EnqueueAsync(request with { TargetId = Guid.NewGuid() }, $"key-{i}")));

        Assert.Equal(3, results.Count(r => r.IsSuccess));
        Assert.All(results.Where(r => !r.IsSuccess), r => Assert.Equal("ai_jobs.too_many", r.Error!.Code));
        Assert.True((await store.EnqueueAsync(NewRequest(), null)).IsSuccess);
        Assert.True((await store.AddCompletedAsync(request, null, "{}")).IsSuccess);

        var running = await store.ClaimAsync();
        Assert.False((await store.EnqueueAsync(request, null)).IsSuccess);
        await store.CompleteAsync(running!, "{}");
        Assert.True((await store.EnqueueAsync(request, null)).IsSuccess);
    }

    [Fact]
    public async Task Expired_jobs_are_skipped_and_results_do_not_stay()
    {
        var store = Store(RedisFixture.NewOptions() with { PendingTtl = TimeSpan.FromSeconds(1), ResultTtl = TimeSpan.FromSeconds(1) });
        var request = NewRequest();
        var expired = (await store.EnqueueAsync(request, "key")).Value;
        await Task.Delay(TimeSpan.FromSeconds(1.5), Ct);

        Assert.Equal("ai_jobs.not_found", (await store.GetAsync(expired)).Error!.Code);
        Assert.Null(await store.ClaimAsync());

        var next = (await store.EnqueueAsync(request, "key")).Value;
        Assert.NotEqual(expired, next);
        await store.CompleteAsync((await store.ClaimAsync())!, "{}");
        await Task.Delay(TimeSpan.FromSeconds(1.5), Ct);
        Assert.Equal("ai_jobs.not_found", (await store.GetAsync(next)).Error!.Code);
    }

    [Fact]
    public async Task Redis_being_down_is_reported_as_ai_unavailable()
    {
        await using var down = await ConnectionMultiplexer.ConnectAsync(
            new ConfigurationOptions { EndPoints = { "127.0.0.1:1" }, AbortOnConnectFail = false, ConnectTimeout = 200, BacklogPolicy = BacklogPolicy.FailFast });
        var store = new RedisAiJobStore(down, RedisFixture.NewOptions());

        Assert.Equal("ai_unavailable", (await store.EnqueueAsync(NewRequest(), null)).Error!.Code);
        Assert.Equal("ai_unavailable", (await store.GetAsync(Guid.NewGuid())).Error!.Code);
    }

    private RedisAiJobStore Store(AiJobOptions options) => new(redis.Connection, options);

    private static AiJobRequest NewRequest() => new(Guid.NewGuid(), AiOperation.Summary, Guid.NewGuid());

    private static async Task<int?[]> PositionsAsync(RedisAiJobStore store, IEnumerable<Guid> ids)
    {
        var positions = new List<int?>();
        foreach (var id in ids)
        {
            positions.Add((await store.GetAsync(id)).Value.Position);
        }

        return [.. positions];
    }
}
