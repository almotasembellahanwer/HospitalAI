using HospitalAI.Modules.Copilot.Contracts;
using HospitalAI.Shared.Kernel;

namespace HospitalAI.Modules.Copilot.Application;

public static class CopilotErrors
{
    public static readonly Error Unavailable =
        Error.Unavailable(AiErrorCodes.Unavailable, "The AI service is unavailable. Try again later.");

    public static readonly Error UnknownModel =
        Error.Failure("ai_settings.unknown_model", "The model is not installed for this provider.");

    public static readonly Error NoRawNotes =
        Error.Failure("copilot.no_raw_notes", "Save some raw notes before drafting with AI.");

    public static readonly Error JobNotFound =
        Error.NotFound("ai_jobs.not_found", "The AI job does not exist or has expired.");

    public static readonly Error TooManyJobs =
        Error.TooManyRequests("ai_jobs.too_many", "Too many AI requests are waiting. Wait for one to finish.");

    public static readonly Error IdempotencyKeyReused =
        Error.Conflict("ai_jobs.key_reused", "This idempotency key was already used for a different request.");
}
