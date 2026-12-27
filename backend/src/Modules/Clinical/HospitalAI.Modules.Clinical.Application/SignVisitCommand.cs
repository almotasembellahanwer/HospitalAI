using FluentValidation;
using HospitalAI.Shared.Kernel;

namespace HospitalAI.Modules.Clinical.Application;

public sealed record SignVisitCommand(Guid VisitId, Guid DoctorId, uint? Version) : ICommand;

internal sealed class SignVisitCommandValidator : AbstractValidator<SignVisitCommand>
{
    public SignVisitCommandValidator() => RuleFor(c => c.Version).NotNull();
}

internal sealed class SignVisitCommandHandler(IVisitRepository visits, TimeProvider time) : ICommandHandler<SignVisitCommand>
{
    public async Task<Result> Handle(SignVisitCommand command, CancellationToken cancellationToken)
    {
        var visit = await visits.FindEditableAsync(command.VisitId, command.DoctorId, command.Version!.Value, cancellationToken);
        if (!visit.IsSuccess)
        {
            return visit;
        }

        var signed = visit.Value.Sign(time.GetUtcNow());
        return signed.IsSuccess ? await visits.SaveChangesAsync(cancellationToken) : signed;
    }
}
