using HospitalAI.Modules.Copilot.Domain;
using HospitalAI.Modules.Identity.Contracts;
using HospitalAI.Modules.Patients.Contracts;
using HospitalAI.Shared.Kernel;

namespace HospitalAI.Modules.Copilot.Application;

/// <summary>What every AI call needs besides its own input.</summary>
public sealed record AiCallContext(string Provider, string Model, string Language, AiPatientContext Patient);

/// <summary>Runs one AI call: times it, and writes exactly one audit row whatever happens.</summary>
public sealed class AiCallRunner(
    IAiSettingsReadModel settings,
    IIdentityModule identity,
    IPatientsModule patients,
    IAiAuditWriter audit,
    TimeProvider time)
{
    public async Task<Result<AiCallContext>> GetContextAsync(Guid userId, Guid patientId, CancellationToken cancellationToken)
    {
        var patient = await patients.GetClinicalContextAsync(patientId, cancellationToken);
        if (!patient.IsSuccess)
        {
            return patient.Error!;
        }

        var language = await identity.GetPreferredLanguageAsync(userId, cancellationToken);
        if (!language.IsSuccess)
        {
            return language.Error!;
        }

        var active = await settings.GetAsync(cancellationToken);
        return new AiCallContext(
            active.Provider,
            active.Model,
            language.Value,
            new AiPatientContext(
                patient.Value.AgeYears, patient.Value.Sex, patient.Value.Allergies, patient.Value.ChronicConditions));
    }

    public async Task<Result<T>> RunAsync<T>(
        AiOperation operation,
        Guid userId,
        Guid patientId,
        AiCallContext context,
        Func<CancellationToken, Task<Result<T>>> send,
        CancellationToken cancellationToken)
    {
        var started = time.GetTimestamp();
        string? errorCode = "unexpected_error";
        try
        {
            var result = await send(cancellationToken);
            errorCode = result.Error?.Code;
            return result.IsSuccess ? result : CopilotErrors.Unavailable;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            errorCode = "cancelled";
            throw;
        }
        finally
        {
            // Not the request's token: a doctor closing the page must not lose the audit row.
            await audit.WriteAsync(
                AiAuditLog.Create(
                    userId,
                    patientId,
                    operation,
                    context.Provider,
                    context.Model,
                    (long)time.GetElapsedTime(started).TotalMilliseconds,
                    errorCode,
                    time.GetUtcNow()),
                CancellationToken.None);
        }
    }
}
