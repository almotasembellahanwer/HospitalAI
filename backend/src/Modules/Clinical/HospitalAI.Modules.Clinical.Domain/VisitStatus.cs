namespace HospitalAI.Modules.Clinical.Domain;

public enum VisitStatus
{
    Draft,
#pragma warning disable CA1720 // "Signed" is the clinical term, not the integer type
    Signed,
#pragma warning restore CA1720
}
