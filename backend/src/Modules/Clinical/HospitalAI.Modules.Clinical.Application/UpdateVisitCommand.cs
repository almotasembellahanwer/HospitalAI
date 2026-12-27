using FluentValidation;
using HospitalAI.Modules.Clinical.Domain;
using HospitalAI.Shared.Kernel;

namespace HospitalAI.Modules.Clinical.Application;

public sealed record UpdateVisitCommand(
    Guid VisitId,
    Guid DoctorId,
    uint? Version,
    string? RawNotes,
    string? Subjective,
    string? Objective,
    string? Assessment,
    string? Plan,
    string? AiModel) : ICommand;

internal sealed class UpdateVisitCommandValidator : AbstractValidator<UpdateVisitCommand>
{
    public UpdateVisitCommandValidator()
    {
        RuleFor(c => c.Version).NotNull();
        RuleFor(c => c.RawNotes).MaximumLength(VisitNote.TextMaxLength);
        RuleFor(c => c.Subjective).MaximumLength(VisitNote.TextMaxLength);
        RuleFor(c => c.Objective).MaximumLength(VisitNote.TextMaxLength);
        RuleFor(c => c.Assessment).MaximumLength(VisitNote.TextMaxLength);
        RuleFor(c => c.Plan).MaximumLength(VisitNote.TextMaxLength);
        RuleFor(c => c.AiModel).MaximumLength(VisitNote.AiModelMaxLength);
    }
}

internal sealed class UpdateVisitCommandHandler(IVisitRepository visits) : ICommandHandler<UpdateVisitCommand>
{
    public async Task<Result> Handle(UpdateVisitCommand command, CancellationToken cancellationToken)
    {
        var visit = await visits.FindEditableAsync(command.VisitId, command.DoctorId, command.Version!.Value, cancellationToken);
        if (!visit.IsSuccess)
        {
            return visit;
        }

        var updated = visit.Value.Update(
            command.RawNotes ?? string.Empty,
            new SoapText(
                command.Subjective ?? string.Empty,
                command.Objective ?? string.Empty,
                command.Assessment ?? string.Empty,
                command.Plan ?? string.Empty),
            string.IsNullOrWhiteSpace(command.AiModel) ? null : command.AiModel);
        return updated.IsSuccess ? await visits.SaveChangesAsync(cancellationToken) : updated;
    }
}
