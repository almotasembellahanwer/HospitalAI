using HospitalAI.Shared.Kernel;

namespace HospitalAI.Modules.Clinical.Domain;

public static class VisitErrors
{
    public static readonly Error NotFound = Error.NotFound("visits.not_found", "Visit note was not found.");
    public static readonly Error NotOwner = Error.Forbidden("visits.not_owner", "Only the doctor who wrote the note can change it.");
    public static readonly Error AlreadySigned = Error.Conflict("visits.already_signed", "The note is signed and can no longer change.");
    public static readonly Error Stale = Error.Conflict("visits.stale", "The note changed since it was loaded. Reload it and try again.");
    public static readonly Error Incomplete = Error.Failure("visits.incomplete", "All four SOAP fields are required before signing.");
}
