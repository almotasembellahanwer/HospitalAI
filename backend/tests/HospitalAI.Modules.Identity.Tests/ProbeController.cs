using HospitalAI.Modules.Identity.Contracts;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HospitalAI.Modules.Identity.Tests;

[ApiController]
[Route("probe")]
public sealed class ProbeController : ControllerBase
{
    [HttpGet("any")]
    public IActionResult Any() => Ok();

    [HttpGet("admin")]
    [Authorize(Policy = IdentityPolicies.Admin)]
    public IActionResult AdminOnly() => Ok();

    [HttpGet("doctor")]
    [Authorize(Policy = IdentityPolicies.Doctor)]
    public IActionResult DoctorOnly() => Ok();
}
