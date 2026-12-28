using HospitalAI.Modules.Patients.Domain;
using HospitalAI.Shared.Kernel;

namespace HospitalAI.Modules.Patients.Application;

public sealed record CreatePatientCommand(
    string? FirstName,
    string? LastName,
    DateOnly? DateOfBirth,
    string? Sex,
    string? Phone,
    IReadOnlyList<string?>? Allergies,
    IReadOnlyList<string?>? ChronicConditions) : ICommand<Guid>, IPatientFields;

internal sealed class CreatePatientCommandValidator(TimeProvider time) : PatientFieldsValidator<CreatePatientCommand>(time);

internal sealed class CreatePatientCommandHandler(IPatientRepository patients, TimeProvider time)
    : ICommandHandler<CreatePatientCommand, Guid>
{
    public async Task<Result<Guid>> Handle(CreatePatientCommand command, CancellationToken cancellationToken)
    {
        var details = command.ToDetails();
        var patient = Patient.Create(
            await patients.NextMrnNumberAsync(cancellationToken),
            details.FirstName,
            details.LastName,
            details.DateOfBirth,
            details.Sex,
            details.Phone,
            details.Allergies,
            details.ChronicConditions,
            time.GetUtcNow());

        patients.Add(patient);
        var saved = await patients.SaveChangesAsync(cancellationToken);
        return saved.IsSuccess ? patient.Id : saved.Error!;
    }
}
