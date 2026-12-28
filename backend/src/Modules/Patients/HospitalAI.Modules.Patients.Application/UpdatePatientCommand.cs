using FluentValidation;
using HospitalAI.Shared.Kernel;

namespace HospitalAI.Modules.Patients.Application;

public sealed record UpdatePatientCommand(
    Guid PatientId,
    uint? Version,
    string? FirstName,
    string? LastName,
    DateOnly? DateOfBirth,
    string? Sex,
    string? Phone,
    IReadOnlyList<string?>? Allergies,
    IReadOnlyList<string?>? ChronicConditions) : ICommand, IPatientFields;

internal sealed class UpdatePatientCommandValidator : PatientFieldsValidator<UpdatePatientCommand>
{
    public UpdatePatientCommandValidator(TimeProvider time) : base(time) => RuleFor(c => c.Version).NotNull();
}

internal sealed class UpdatePatientCommandHandler(IPatientRepository patients) : ICommandHandler<UpdatePatientCommand>
{
    public async Task<Result> Handle(UpdatePatientCommand command, CancellationToken cancellationToken)
    {
        var patient = await patients.FindAsync(command.PatientId, cancellationToken);
        if (patient is null)
        {
            return PatientErrors.NotFound;
        }

        if (patient.Version != command.Version!.Value)
        {
            return PatientErrors.Stale;
        }

        patient.Update(command.ToDetails());
        return await patients.SaveChangesAsync(cancellationToken);
    }
}
