using HospitalAI.Modules.Identity.Application;
using HospitalAI.Modules.Identity.Domain;
using Microsoft.AspNetCore.Identity;

namespace HospitalAI.Modules.Identity.Infrastructure;

internal sealed class PasswordHasherAdapter : IPasswordHasher
{
    private readonly PasswordHasher<User> _hasher = new();

    public string Hash(string password) => _hasher.HashPassword(null!, password);

    public bool Verify(string passwordHash, string password) =>
        _hasher.VerifyHashedPassword(null!, passwordHash, password) != PasswordVerificationResult.Failed;
}
