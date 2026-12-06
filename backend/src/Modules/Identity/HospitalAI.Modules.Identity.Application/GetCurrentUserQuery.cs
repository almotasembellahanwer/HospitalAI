using HospitalAI.Modules.Identity.Contracts;
using HospitalAI.Shared.Kernel;

namespace HospitalAI.Modules.Identity.Application;

public sealed record GetCurrentUserQuery(Guid UserId) : IQuery<CurrentUserDto>;

internal sealed class GetCurrentUserQueryHandler(IUserReadModel users) : IQueryHandler<GetCurrentUserQuery, CurrentUserDto>
{
    public async Task<Result<CurrentUserDto>> Handle(GetCurrentUserQuery query, CancellationToken cancellationToken)
    {
        var user = await users.FindActiveByIdAsync(query.UserId, cancellationToken);
        return user is null
            ? Error.Unauthorized("auth.not_authenticated", "The session is no longer valid.")
            : user;
    }
}
