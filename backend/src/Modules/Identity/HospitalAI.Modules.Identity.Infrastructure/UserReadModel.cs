using HospitalAI.Modules.Identity.Application;
using HospitalAI.Modules.Identity.Contracts;
using Microsoft.EntityFrameworkCore;

namespace HospitalAI.Modules.Identity.Infrastructure;

internal sealed class UserReadModel(IdentityDbContext db) : IUserReadModel
{
    public async Task<CurrentUserDto?> FindActiveByIdAsync(Guid id, CancellationToken cancellationToken)
    {
        var row = await db.Users
            .AsNoTracking()
            .Where(u => u.Id == id && u.IsActive)
            .Select(u => new { u.Id, u.Email, u.FullName, u.Role, u.PreferredLanguage })
            .FirstOrDefaultAsync(cancellationToken);

        return row is null
            ? null
            : new CurrentUserDto(row.Id, row.Email, row.FullName, row.Role.ToString(), row.PreferredLanguage.ToString().ToLowerInvariant());
    }
}
