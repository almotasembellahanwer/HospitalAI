using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace HospitalAI.Modules.Copilot.Tests;

public sealed record JobView(Guid Id, string Operation, string Status, int? Position, JsonElement? Result, string? ErrorCode);

public static class JobClient
{
    public static async Task<Guid> AcceptedIdAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        var id = (await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken)).GetProperty("jobId").GetGuid();
        Assert.Equal($"/api/ai/jobs/{id}", response.Headers.Location!.ToString());
        return id;
    }

    public static async Task<JobView> FinishedAsync(
        HttpClient client, Task<HttpResponseMessage> accepted, CancellationToken cancellationToken)
    {
        var id = await AcceptedIdAsync(await accepted, cancellationToken);
        return await UntilAsync(client, id, job => job.Status is "Completed" or "Failed", cancellationToken);
    }

    public static async Task<JobView> UntilAsync(
        HttpClient client, Guid id, Func<JobView, bool> reached, CancellationToken cancellationToken)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(TimeSpan.FromSeconds(20));
        while (true)
        {
            var job = await client.GetFromJsonAsync<JobView>(new Uri($"/api/ai/jobs/{id}", UriKind.Relative), limit.Token);
            if (reached(job!))
            {
                return job!;
            }

            await Task.Delay(50, limit.Token);
        }
    }
}
