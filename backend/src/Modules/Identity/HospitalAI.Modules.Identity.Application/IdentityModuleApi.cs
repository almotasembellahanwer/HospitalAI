using HospitalAI.Modules.Identity.Contracts;
using HospitalAI.Shared.Kernel;

namespace HospitalAI.Modules.Identity.Application;

public sealed class IdentityModuleApi(IQueryHandler<GetCurrentUserQuery, CurrentUserDto> currentUser) : IIdentityModule
{
    public async Task<Result<string>> GetPreferredLanguageAsync(Guid userId, CancellationToken cancellationToken)
    {
        var user = await currentUser.Handle(new GetCurrentUserQuery(userId), cancellationToken);
        return user.IsSuccess ? user.Value.PreferredLanguage : user.Error!;
    }
}
