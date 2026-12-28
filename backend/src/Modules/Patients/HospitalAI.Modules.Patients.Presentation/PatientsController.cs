using HospitalAI.Modules.Identity.Contracts;
using HospitalAI.Modules.Patients.Application;
using HospitalAI.Shared.Infrastructure.Http;
using HospitalAI.Shared.Kernel;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace HospitalAI.Modules.Patients.Presentation;

public sealed record CreatePatientRequest(
    string? FirstName,
    string? LastName,
    DateOnly? DateOfBirth,
    string? Sex,
    string? Phone,
    IReadOnlyList<string?>? Allergies,
    IReadOnlyList<string?>? ChronicConditions);

public sealed record CreatedPatientResponse(Guid Id);

public sealed record UpdatePatientRequest(
    uint? Version,
    string? FirstName,
    string? LastName,
    DateOnly? DateOfBirth,
    string? Sex,
    string? Phone,
    IReadOnlyList<string?>? Allergies,
    IReadOnlyList<string?>? ChronicConditions);

[ApiController]
[System.Diagnostics.CodeAnalysis.SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "MVC action")]
[Route("api/patients")]
[Authorize(Policy = IdentityPolicies.Doctor)]
public sealed class PatientsController : ControllerBase
{
    [HttpPost]
    public async Task<IResult> Create(
        CreatePatientRequest request,
        [FromServices] ICommandHandler<CreatePatientCommand, Guid> createPatient,
        CancellationToken cancellationToken)
    {
        var created = await createPatient.Handle(
            new CreatePatientCommand(
                request.FirstName,
                request.LastName,
                request.DateOfBirth,
                request.Sex,
                request.Phone,
                request.Allergies,
                request.ChronicConditions),
            cancellationToken);

        return created.IsSuccess
            ? TypedResults.Created($"/api/patients/{created.Value}", new CreatedPatientResponse(created.Value))
            : created.ToHttpResult();
    }

    [HttpGet]
    public async Task<IResult> Search(
        [FromServices] IQueryHandler<SearchPatientsQuery, PatientPageDto> searchPatients,
        CancellationToken cancellationToken,
        [FromQuery] string? search = null,
        [FromQuery] int page = 1) =>
        (await searchPatients.Handle(new SearchPatientsQuery(search, page), cancellationToken)).ToHttpResult();

    [HttpGet("{id:guid}")]
    public async Task<IResult> Get(
        Guid id,
        [FromServices] IQueryHandler<GetPatientQuery, PatientDto> getPatient,
        CancellationToken cancellationToken) =>
        (await getPatient.Handle(new GetPatientQuery(id), cancellationToken)).ToHttpResult();

    [HttpPut("{id:guid}")]
    public async Task<IResult> Update(
        Guid id,
        UpdatePatientRequest request,
        [FromServices] ICommandHandler<UpdatePatientCommand> updatePatient,
        CancellationToken cancellationToken) =>
        (await updatePatient.Handle(
            new UpdatePatientCommand(
                id,
                request.Version,
                request.FirstName,
                request.LastName,
                request.DateOfBirth,
                request.Sex,
                request.Phone,
                request.Allergies,
                request.ChronicConditions),
            cancellationToken)).ToHttpResult();
}
