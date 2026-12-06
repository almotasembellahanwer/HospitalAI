using HospitalAI.Modules.Identity.Domain;

namespace HospitalAI.Modules.Identity.Tests;

public class UserTests
{
    [Fact]
    public void Create_with_valid_values_returns_an_active_user()
    {
        var result = User.Create("  Doctor@Hospital.Local ", " Dr. Who ", Role.Doctor, Language.Ar, "hash");

        Assert.True(result.IsSuccess);
        var user = result.Value;
        Assert.Equal("doctor@hospital.local", user.Email);
        Assert.Equal("Dr. Who", user.FullName);
        Assert.Equal(Role.Doctor, user.Role);
        Assert.Equal(Language.Ar, user.PreferredLanguage);
        Assert.True(user.IsActive);
        Assert.NotEqual(Guid.Empty, user.Id);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_rejects_an_empty_email(string? email)
    {
        var result = User.Create(email, "Name", Role.Admin, Language.En, "hash");

        Assert.Equal("user.email_required", result.Error!.Code);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_rejects_an_empty_full_name(string? fullName)
    {
        var result = User.Create("a@b.c", fullName, Role.Admin, Language.En, "hash");

        Assert.Equal("user.full_name_required", result.Error!.Code);
    }

    [Fact]
    public void Create_accepts_a_full_name_at_the_limit_and_rejects_one_over()
    {
        var atLimit = User.Create("a@b.c", new string('x', User.FullNameMaxLength), Role.Admin, Language.En, "hash");
        var overLimit = User.Create("a@b.c", new string('x', User.FullNameMaxLength + 1), Role.Admin, Language.En, "hash");

        Assert.True(atLimit.IsSuccess);
        Assert.Equal("user.full_name_too_long", overLimit.Error!.Code);
    }

    [Fact]
    public void Create_rejects_an_email_over_the_limit()
    {
        var result = User.Create(new string('x', User.EmailMaxLength + 1), "Name", Role.Admin, Language.En, "hash");

        Assert.Equal("user.email_too_long", result.Error!.Code);
    }

    [Fact]
    public void Create_rejects_an_undefined_role()
    {
        var result = User.Create("a@b.c", "Name", (Role)99, Language.En, "hash");

        Assert.Equal("user.role_invalid", result.Error!.Code);
    }

    [Fact]
    public void Create_rejects_an_undefined_language()
    {
        var result = User.Create("a@b.c", "Name", Role.Admin, (Language)99, "hash");

        Assert.Equal("user.language_invalid", result.Error!.Code);
    }

    [Fact]
    public void Create_rejects_a_missing_password_hash()
    {
        var result = User.Create("a@b.c", "Name", Role.Admin, Language.En, null);

        Assert.Equal("user.password_hash_required", result.Error!.Code);
    }
}
