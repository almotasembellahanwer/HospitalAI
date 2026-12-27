using HospitalAI.Modules.Copilot.Application;
using HospitalAI.Modules.Identity.Contracts;
using HospitalAI.Shared.Infrastructure.Http;
using HospitalAI.Shared.Kernel;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace HospitalAI.Modules.Copilot.Presentation;

public sealed record UpdateAiSettingsRequest(string? Provider, string? Model);

[ApiController]
[System.Diagnostics.CodeAnalysis.SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "MVC action")]
[Route("api/admin/ai")]
[Authorize(Policy = IdentityPolicies.Admin)]
public sealed class AiSettingsController : ControllerBase
{
    [HttpGet("providers")]
    public async Task<IResult> Providers(
        [FromServices] IQueryHandler<GetAiProvidersQuery, IReadOnlyList<AiProviderDto>> getProviders,
        CancellationToken cancellationToken) =>
        (await getProviders.Handle(new GetAiProvidersQuery(), cancellationToken)).ToHttpResult();

    [HttpGet("settings")]
    public async Task<IResult> Settings(
        [FromServices] IQueryHandler<GetAiSettingsQuery, AiSettingsDto> getSettings,
        CancellationToken cancellationToken) =>
        (await getSettings.Handle(new GetAiSettingsQuery(), cancellationToken)).ToHttpResult();

    [HttpPut("settings")]
    public async Task<IResult> Update(
        UpdateAiSettingsRequest request,
        [FromServices] ICommandHandler<UpdateAiSettingsCommand> updateSettings,
        CancellationToken cancellationToken) =>
        (await updateSettings.Handle(
            new UpdateAiSettingsCommand(request.Provider, request.Model, User.UserId()), cancellationToken)).ToHttpResult();
}
