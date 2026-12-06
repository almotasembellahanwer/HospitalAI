using HospitalAI.Shared.Kernel;

namespace HospitalAI.Modules.Identity.Domain;

public sealed class User : Entity
{
    public const int EmailMaxLength = 254;
    public const int FullNameMaxLength = 200;

    private User()
    {
    }

    public string Email { get; private set; } = string.Empty;
    public string FullName { get; private set; } = string.Empty;
    public string PasswordHash { get; private set; } = string.Empty;
    public Role Role { get; private set; }
    public Language PreferredLanguage { get; private set; }
    public bool IsActive { get; private set; } = true;

    public void ChangeLanguage(Language language) => PreferredLanguage = language;

    public static Result<User> Create(
        string? email,
        string? fullName,
        Role role,
        Language preferredLanguage,
        string? passwordHash)
    {
        var normalizedEmail = email?.Trim().ToLowerInvariant();
        var trimmedName = fullName?.Trim();

        if (string.IsNullOrEmpty(normalizedEmail))
        {
            return Error.Failure("user.email_required", "Email is required.");
        }

        if (normalizedEmail.Length > EmailMaxLength)
        {
            return Error.Failure("user.email_too_long", $"Email must be at most {EmailMaxLength} characters.");
        }

        if (string.IsNullOrEmpty(trimmedName))
        {
            return Error.Failure("user.full_name_required", "Full name is required.");
        }

        if (trimmedName.Length > FullNameMaxLength)
        {
            return Error.Failure("user.full_name_too_long", $"Full name must be at most {FullNameMaxLength} characters.");
        }

        if (!Enum.IsDefined(role))
        {
            return Error.Failure("user.role_invalid", "Role must be Admin or Doctor.");
        }

        if (!Enum.IsDefined(preferredLanguage))
        {
            return Error.Failure("user.language_invalid", "Preferred language must be en or ar.");
        }

        if (string.IsNullOrEmpty(passwordHash))
        {
            return Error.Failure("user.password_hash_required", "Password hash is required.");
        }

        return new User
        {
            Email = normalizedEmail,
            FullName = trimmedName,
            PasswordHash = passwordHash,
            Role = role,
            PreferredLanguage = preferredLanguage,
        };
    }
}
