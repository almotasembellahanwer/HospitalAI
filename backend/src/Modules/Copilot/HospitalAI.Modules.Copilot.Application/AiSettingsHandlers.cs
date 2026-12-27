using FluentValidation;
using HospitalAI.Modules.Copilot.Domain;
using HospitalAI.Shared.Kernel;

namespace HospitalAI.Modules.Copilot.Application;

public sealed record GetAiProvidersQuery : IQuery<IReadOnlyList<AiProviderDto>>;

internal sealed class GetAiProvidersQueryHandler(IAiClient ai)
    : IQueryHandler<GetAiProvidersQuery, IReadOnlyList<AiProviderDto>>
{
    public async Task<Result<IReadOnlyList<AiProviderDto>>> Handle(GetAiProvidersQuery query, CancellationToken cancellationToken)
    {
        var providers = await ai.GetProvidersAsync(cancellationToken);
        return providers.IsSuccess ? providers : CopilotErrors.Unavailable;
    }
}

public sealed record GetAiSettingsQuery : IQuery<AiSettingsDto>;

internal sealed class GetAiSettingsQueryHandler(IAiSettingsReadModel settings) : IQueryHandler<GetAiSettingsQuery, AiSettingsDto>
{
    public async Task<Result<AiSettingsDto>> Handle(GetAiSettingsQuery query, CancellationToken cancellationToken) =>
        await settings.GetAsync(cancellationToken);
}

public sealed record UpdateAiSettingsCommand(string? Provider, string? Model, Guid UserId) : ICommand;

internal sealed class UpdateAiSettingsCommandValidator : AbstractValidator<UpdateAiSettingsCommand>
{
    public UpdateAiSettingsCommandValidator()
    {
        RuleFor(c => c.Provider).NotEmpty().MaximumLength(AiSettings.NameMaxLength);
        RuleFor(c => c.Model).NotEmpty().MaximumLength(AiSettings.NameMaxLength);
    }
}

internal sealed class UpdateAiSettingsCommandHandler(IAiClient ai, IAiSettingsRepository settings, TimeProvider time)
    : ICommandHandler<UpdateAiSettingsCommand>
{
    public async Task<Result> Handle(UpdateAiSettingsCommand command, CancellationToken cancellationToken)
    {
        var providers = await ai.GetProvidersAsync(cancellationToken);
        if (!providers.IsSuccess)
        {
            return CopilotErrors.Unavailable;
        }

        var provider = providers.Value.FirstOrDefault(p => p.Provider == command.Provider);
        if (provider is { Available: false })
        {
            return CopilotErrors.Unavailable;
        }

        if (provider is null || !provider.Models.Contains(command.Model!))
        {
            return CopilotErrors.UnknownModel;
        }

        var current = await settings.GetAsync(cancellationToken);
        current.Change(command.Provider!, command.Model!, command.UserId, time.GetUtcNow());
        await settings.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
