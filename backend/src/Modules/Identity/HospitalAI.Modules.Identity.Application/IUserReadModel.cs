using HospitalAI.Modules.Identity.Contracts;

namespace HospitalAI.Modules.Identity.Application;

public interface IUserReadModel
{
    Task<CurrentUserDto?> FindActiveByIdAsync(Guid id, CancellationToken cancellationToken);
}
