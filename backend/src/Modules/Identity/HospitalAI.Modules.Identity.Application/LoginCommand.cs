using FluentValidation;
using HospitalAI.Modules.Identity.Domain;
using HospitalAI.Shared.Kernel;

namespace HospitalAI.Modules.Identity.Application;

public sealed record LoginCommand(string? Email, string? Password) : ICommand<Guid>;

internal sealed class LoginCommandValidator : AbstractValidator<LoginCommand>
{
    public LoginCommandValidator()
    {
        RuleFor(c => c.Email).NotEmpty().MaximumLength(User.EmailMaxLength).EmailAddress();
        RuleFor(c => c.Password).NotEmpty();
    }
}

internal sealed class LoginCommandHandler(IUserRepository users, IPasswordHasher hasher)
    : ICommandHandler<LoginCommand, Guid>
{
    private static readonly Error InvalidCredentials =
        Error.Unauthorized("auth.invalid_credentials", "Email or password is incorrect.");

    public async Task<Result<Guid>> Handle(LoginCommand command, CancellationToken cancellationToken)
    {
        var user = await users.FindByEmailAsync(command.Email!.Trim().ToLowerInvariant(), cancellationToken);
        if (user is null || !user.IsActive || !hasher.Verify(user.PasswordHash, command.Password!))
        {
            return InvalidCredentials;
        }

        return user.Id;
    }
}
