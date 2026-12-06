using System.Security.Claims;
using HospitalAI.Modules.Identity.Application;
using HospitalAI.Modules.Identity.Contracts;
using HospitalAI.Shared.Infrastructure.Http;
using HospitalAI.Shared.Kernel;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace HospitalAI.Modules.Identity.Presentation;

public sealed record LoginRequest(string? Email, string? Password);

public sealed record SetLanguageRequest(string? Language);

[ApiController]
[Route("api/auth")]
public sealed class AuthController : ControllerBase
{
    [HttpPost("login")]
    [AllowAnonymous]
    public async Task<IResult> Login(
        LoginRequest request,
        [FromServices] ICommandHandler<LoginCommand, Guid> login,
        [FromServices] IQueryHandler<GetCurrentUserQuery, CurrentUserDto> currentUser,
        CancellationToken cancellationToken)
    {
        var loggedIn = await login.Handle(new LoginCommand(request.Email, request.Password), cancellationToken);
        if (!loggedIn.IsSuccess)
        {
            return loggedIn.ToHttpResult();
        }

        var user = await currentUser.Handle(new GetCurrentUserQuery(loggedIn.Value), cancellationToken);
        if (!user.IsSuccess)
        {
            return user.ToHttpResult();
        }

        var identity = new ClaimsIdentity(
            [
                new Claim(ClaimTypes.NameIdentifier, user.Value.Id.ToString()),
                new Claim(ClaimTypes.Name, user.Value.FullName),
                new Claim(ClaimTypes.Role, user.Value.Role),
            ],
            CookieAuthenticationDefaults.AuthenticationScheme);
        await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity));

        return user.ToHttpResult();
    }

    [HttpPost("logout")]
    public async Task<IResult> Logout()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return TypedResults.NoContent();
    }

    [HttpGet("me")]
    public async Task<IResult> Me(
        [FromServices] IQueryHandler<GetCurrentUserQuery, CurrentUserDto> currentUser,
        CancellationToken cancellationToken) =>
        (await currentUser.Handle(new GetCurrentUserQuery(CurrentUserId()), cancellationToken)).ToHttpResult();

    [HttpPut("me/language")]
    public async Task<IResult> SetLanguage(
        SetLanguageRequest request,
        [FromServices] ICommandHandler<SetLanguageCommand> setLanguage,
        CancellationToken cancellationToken) =>
        (await setLanguage.Handle(new SetLanguageCommand(CurrentUserId(), request.Language), cancellationToken)).ToHttpResult();

    private Guid CurrentUserId() => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
}
