using HospitalAI.Modules.Copilot.Application;
using HospitalAI.Modules.Identity.Contracts;
using HospitalAI.Shared.Infrastructure.Http;
using HospitalAI.Shared.Kernel;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace HospitalAI.Modules.Copilot.Presentation;

[ApiController]
[Route("api")]
[Authorize(Policy = IdentityPolicies.Doctor)]
public sealed class CopilotController : ControllerBase
{
    [HttpPost("visits/{id:guid}/ai/soap-draft")]
    public async Task<IResult> DraftSoap(
        Guid id,
        [FromServices] IQueryHandler<GenerateSoapDraftQuery, SoapDraftDto> draftSoap,
        CancellationToken cancellationToken) =>
        (await draftSoap.Handle(new GenerateSoapDraftQuery(id, User.UserId()), cancellationToken)).ToHttpResult();

    [HttpPost("patients/{id:guid}/ai/summary")]
    public async Task<IResult> Summarize(
        Guid id,
        [FromServices] IQueryHandler<GeneratePatientSummaryQuery, PatientSummaryDto> summarize,
        CancellationToken cancellationToken) =>
        (await summarize.Handle(new GeneratePatientSummaryQuery(id, User.UserId()), cancellationToken)).ToHttpResult();
}
