using HospitalAI.Modules.Identity.Application;
using HospitalAI.Modules.Identity.Domain;
using Microsoft.EntityFrameworkCore;

namespace HospitalAI.Modules.Identity.Infrastructure;

internal sealed class UserRepository(IdentityDbContext db, UserCache cache) : IUserRepository
{
    public Task<User?> FindByEmailAsync(string email, CancellationToken cancellationToken) =>
        db.Users.FirstOrDefaultAsync(u => u.Email == email, cancellationToken);

    public Task<User?> FindByIdAsync(Guid id, CancellationToken cancellationToken) =>
        db.Users.FirstOrDefaultAsync(u => u.Id == id, cancellationToken);

    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        var changed = db.ChangeTracker.Entries<User>()
            .Where(e => e.State == EntityState.Modified)
            .Select(e => e.Entity.Id)
            .ToList();
        await db.SaveChangesAsync(cancellationToken);
        foreach (var id in changed)
        {
            await cache.ForgetAsync(id);
        }
    }
}
