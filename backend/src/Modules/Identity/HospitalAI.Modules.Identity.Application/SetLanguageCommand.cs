using FluentValidation;
using HospitalAI.Modules.Identity.Domain;
using HospitalAI.Shared.Kernel;

namespace HospitalAI.Modules.Identity.Application;

public sealed record SetLanguageCommand(Guid UserId, string? Language) : ICommand;

internal sealed class SetLanguageCommandValidator : AbstractValidator<SetLanguageCommand>
{
    public SetLanguageCommandValidator() =>
        RuleFor(c => c.Language).NotEmpty().Must(l => l is "en" or "ar").WithMessage("Language must be 'en' or 'ar'.");
}

internal sealed class SetLanguageCommandHandler(IUserRepository users) : ICommandHandler<SetLanguageCommand>
{
    public async Task<Result> Handle(SetLanguageCommand command, CancellationToken cancellationToken)
    {
        var user = await users.FindByIdAsync(command.UserId, cancellationToken);
        if (user is null || !user.IsActive)
        {
            return Error.Unauthorized("auth.not_authenticated", "The session is no longer valid.");
        }

        user.ChangeLanguage(command.Language == "ar" ? Language.Ar : Language.En);
        await users.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
