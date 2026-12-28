using HospitalAI.Shared.Kernel;

namespace HospitalAI.Modules.Patients.Application;

public static class PatientErrors
{
    public static readonly Error NotFound = Error.NotFound("patients.not_found", "Patient was not found.");
    public static readonly Error Stale = Error.Conflict("patients.stale", "The patient changed since it was loaded. Reload it and try again.");
}
