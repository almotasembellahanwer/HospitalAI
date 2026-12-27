using System.Security.Cryptography;
using System.Text.Json;
using HospitalAI.Modules.Copilot.Application;
using HospitalAI.Shared.Infrastructure.Redis;
using StackExchange.Redis;

namespace HospitalAI.Modules.Copilot.Infrastructure;

public sealed class RedisAiSummaryCache(IConnectionMultiplexer redis) : IAiSummaryCache
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromHours(24);

    public static string Key(Guid patientId, string language) => $"ai-summary:{patientId}:{language}";

    public async Task<PatientSummaryDto?> FindAsync(Guid patientId, AiSummaryRequest request)
    {
        try
        {
            var stored = await redis.GetDatabase().StringGetAsync(Key(patientId, request.Language));
            var entry = stored.IsNull ? null : JsonSerializer.Deserialize<Entry>((string)stored!);
            return entry?.Fingerprint == Fingerprint(request) ? entry.Summary : null;
        }
        catch (Exception exception) when (RedisFailure.Is(exception) || exception is JsonException)
        {
            return null;
        }
    }

    public async Task StoreAsync(Guid patientId, AiSummaryRequest request, PatientSummaryDto summary)
    {
        try
        {
            await redis.GetDatabase().StringSetAsync(
                Key(patientId, request.Language),
                JsonSerializer.Serialize(new Entry(Fingerprint(request), summary)),
                Lifetime);
        }
        catch (Exception exception) when (RedisFailure.Is(exception))
        {
            return;
        }
    }

    private static string Fingerprint(AiSummaryRequest request) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(request)));

    private sealed record Entry(string Fingerprint, PatientSummaryDto Summary);
}
