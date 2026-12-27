using HospitalAI.Modules.Clinical.Application;
using HospitalAI.Modules.Identity.Contracts;
using HospitalAI.Shared.Infrastructure.Http;
using HospitalAI.Shared.Kernel;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace HospitalAI.Modules.Clinical.Presentation;

public sealed record CreateVisitRequest(Guid? PatientId, string? RawNotes);

public sealed record CreatedVisitResponse(Guid Id);

public sealed record UpdateVisitRequest(
    uint? Version,
    string? RawNotes,
    string? Subjective,
    string? Objective,
    string? Assessment,
    string? Plan,
    string? AiModel);

public sealed record SignVisitRequest(uint? Version);

[ApiController]
[System.Diagnostics.CodeAnalysis.SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "MVC action")]
[Route("api")]
[Authorize(Policy = IdentityPolicies.Doctor)]
public sealed class VisitsController : ControllerBase
{
    [HttpGet("patients/{patientId:guid}/visits")]
    public async Task<IResult> List(
        Guid patientId,
        [FromServices] IQueryHandler<GetPatientVisitsQuery, IReadOnlyList<VisitListItemDto>> getVisits,
        CancellationToken cancellationToken) =>
        (await getVisits.Handle(new GetPatientVisitsQuery(patientId), cancellationToken)).ToHttpResult();

    [HttpGet("visits/{id:guid}")]
    public async Task<IResult> Get(
        Guid id,
        [FromServices] IQueryHandler<GetVisitQuery, VisitDto> getVisit,
        CancellationToken cancellationToken) =>
        (await getVisit.Handle(new GetVisitQuery(id), cancellationToken)).ToHttpResult();

    [HttpPost("visits")]
    public async Task<IResult> Create(
        CreateVisitRequest request,
        [FromServices] ICommandHandler<CreateVisitCommand, Guid> createVisit,
        CancellationToken cancellationToken)
    {
        var created = await createVisit.Handle(
            new CreateVisitCommand(request.PatientId, User.UserId(), request.RawNotes), cancellationToken);

        return created.IsSuccess
            ? TypedResults.Created($"/api/visits/{created.Value}", new CreatedVisitResponse(created.Value))
            : created.ToHttpResult();
    }

    [HttpPut("visits/{id:guid}")]
    public async Task<IResult> Update(
        Guid id,
        UpdateVisitRequest request,
        [FromServices] ICommandHandler<UpdateVisitCommand> updateVisit,
        CancellationToken cancellationToken) =>
        (await updateVisit.Handle(
            new UpdateVisitCommand(
                id,
                User.UserId(),
                request.Version,
                request.RawNotes,
                request.Subjective,
                request.Objective,
                request.Assessment,
                request.Plan,
                request.AiModel),
            cancellationToken)).ToHttpResult();

    [HttpPost("visits/{id:guid}/sign")]
    public async Task<IResult> Sign(
        Guid id,
        SignVisitRequest request,
        [FromServices] ICommandHandler<SignVisitCommand> signVisit,
        CancellationToken cancellationToken) =>
        (await signVisit.Handle(new SignVisitCommand(id, User.UserId(), request.Version), cancellationToken)).ToHttpResult();
}
