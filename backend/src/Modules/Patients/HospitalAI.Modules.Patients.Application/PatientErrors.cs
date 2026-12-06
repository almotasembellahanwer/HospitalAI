using HospitalAI.Shared.Kernel;

namespace HospitalAI.Modules.Patients.Application;

internal static class PatientErrors
{
    public static readonly Error NotFound = Error.NotFound("patients.not_found", "Patient was not found.");
}
