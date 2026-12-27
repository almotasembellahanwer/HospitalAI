using HospitalAI.Shared.Kernel;

namespace HospitalAI.Modules.Identity.Contracts;

public interface IIdentityModule
{
    /// <summary>The active user's language, "en" or "ar".</summary>
    Task<Result<string>> GetPreferredLanguageAsync(Guid userId, CancellationToken cancellationToken);
}
