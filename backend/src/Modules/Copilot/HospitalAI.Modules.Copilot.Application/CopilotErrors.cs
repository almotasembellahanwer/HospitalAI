using HospitalAI.Modules.Copilot.Contracts;
using HospitalAI.Shared.Kernel;

namespace HospitalAI.Modules.Copilot.Application;

internal static class CopilotErrors
{
    public static readonly Error Unavailable =
        Error.Unavailable(AiErrorCodes.Unavailable, "The AI service is unavailable. Try again later.");

    public static readonly Error UnknownModel =
        Error.Failure("ai_settings.unknown_model", "The model is not installed for this provider.");

    public static readonly Error NoRawNotes =
        Error.Failure("copilot.no_raw_notes", "Save some raw notes before drafting with AI.");
}
