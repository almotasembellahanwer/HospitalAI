using FluentValidation;
using HospitalAI.Modules.Clinical.Domain;
using HospitalAI.Modules.Patients.Contracts;
using HospitalAI.Shared.Kernel;

namespace HospitalAI.Modules.Clinical.Application;

public sealed record CreateVisitCommand(Guid? PatientId, Guid DoctorId, string? RawNotes) : ICommand<Guid>;

internal sealed class CreateVisitCommandValidator : AbstractValidator<CreateVisitCommand>
{
    public CreateVisitCommandValidator()
    {
        RuleFor(c => c.PatientId).NotEmpty();
        RuleFor(c => c.RawNotes).MaximumLength(VisitNote.TextMaxLength);
    }
}

internal sealed class CreateVisitCommandHandler(IVisitRepository visits, IPatientsModule patients, TimeProvider time)
    : ICommandHandler<CreateVisitCommand, Guid>
{
    public async Task<Result<Guid>> Handle(CreateVisitCommand command, CancellationToken cancellationToken)
    {
        var patientId = command.PatientId!.Value;
        var patient = await patients.GetClinicalContextAsync(patientId, cancellationToken);
        if (!patient.IsSuccess)
        {
            return patient.Error!;
        }

        var visit = VisitNote.Create(patientId, command.DoctorId, command.RawNotes ?? string.Empty, time.GetUtcNow());
        visits.Add(visit);
        var saved = await visits.SaveChangesAsync(cancellationToken);
        return saved.IsSuccess ? visit.Id : saved.Error!;
    }
}
