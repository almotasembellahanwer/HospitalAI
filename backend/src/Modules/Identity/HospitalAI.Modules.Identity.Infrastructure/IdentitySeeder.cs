using HospitalAI.Modules.Identity.Application;
using HospitalAI.Modules.Identity.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace HospitalAI.Modules.Identity.Infrastructure;

internal sealed class IdentitySeeder(IdentityDbContext db, IPasswordHasher hasher, IConfiguration configuration)
{
    private const string AdminEmail = "admin@hospital.local";
    private const string DoctorEmail = "doctor@hospital.local";

    public async Task SeedAsync(CancellationToken cancellationToken)
    {
        await SeedUserAsync(AdminEmail, "Admin User", Role.Admin, "Seed:AdminPassword", cancellationToken);
        await SeedUserAsync(DoctorEmail, "Doctor User", Role.Doctor, "Seed:DoctorPassword", cancellationToken);
    }

    private async Task SeedUserAsync(string email, string fullName, Role role, string passwordKey, CancellationToken cancellationToken)
    {
        if (await db.Users.AnyAsync(u => u.Email == email, cancellationToken))
        {
            return;
        }

        var password = configuration[passwordKey];
        if (string.IsNullOrWhiteSpace(password))
        {
            throw new InvalidOperationException(
                $"Cannot seed {email}: configuration key '{passwordKey}' is not set. Set it with: dotnet user-secrets set \"{passwordKey}\" \"<password>\" --project backend/src/Bootstrapper/HospitalAI.Host");
        }

        var user = User.Create(email, fullName, role, Language.En, hasher.Hash(password));
        if (!user.IsSuccess)
        {
            throw new InvalidOperationException($"Cannot seed {email}: {user.Error!.Message}");
        }

        db.Users.Add(user.Value);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            db.ChangeTracker.Clear();
        }
    }
}
