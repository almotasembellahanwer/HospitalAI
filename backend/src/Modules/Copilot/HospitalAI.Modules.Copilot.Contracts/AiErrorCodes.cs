namespace HospitalAI.Modules.Copilot.Contracts;

public static class AiErrorCodes
{
    /// <summary>The one code clients see for any AI failure. The audit log keeps the specific reason.</summary>
    public const string Unavailable = "ai_unavailable";
}
