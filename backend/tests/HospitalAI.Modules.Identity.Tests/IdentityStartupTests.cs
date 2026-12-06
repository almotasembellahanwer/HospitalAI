using HospitalAI.Modules.Identity.Domain;
using HospitalAI.Modules.Identity.Infrastructure;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace HospitalAI.Modules.Identity.Tests;

public class IdentityStartupTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    [Fact]
    public async Task Start_on_an_empty_database_creates_the_identity_schema_and_users_table()
    {
        var connectionString = await postgres.CreateDatabaseAsync();
        await using var factory = new IdentityHostFactory(connectionString);

        factory.CreateClient();

        Assert.Equal(1L, await ScalarAsync(connectionString,
            "SELECT count(*) FROM information_schema.tables WHERE table_schema = 'identity' AND table_name = 'Users'"));
    }

    [Fact]
    public async Task Second_start_applies_no_new_migration_and_keeps_the_users()
    {
        var connectionString = await postgres.CreateDatabaseAsync();
        string[] firstHashes;
        await using (var first = new IdentityHostFactory(connectionString))
        {
            first.CreateClient();
            firstHashes = await first.CreateDbContext().Users.OrderBy(u => u.Email).Select(u => u.PasswordHash).ToArrayAsync(TestContext.Current.CancellationToken);
        }

        await using var second = new IdentityHostFactory(connectionString);
        second.CreateClient();

        var users = await second.CreateDbContext().Users.OrderBy(u => u.Email).ToListAsync(TestContext.Current.CancellationToken);
        Assert.Equal(2, users.Count);
        Assert.Equal(firstHashes, users.Select(u => u.PasswordHash));
        Assert.Equal(1L, await ScalarAsync(connectionString, "SELECT count(*) FROM identity.\"__EFMigrationsHistory\""));
    }

    [Fact]
    public async Task Start_with_the_database_down_fails_with_a_clear_error()
    {
        await using var factory = new IdentityHostFactory("Host=127.0.0.1;Port=1;Database=x;Username=x;Password=x;Timeout=2");

        var exception = Assert.ThrowsAny<Exception>(() => factory.CreateClient());

        Assert.Contains("Cannot reach the PostgreSQL database", Flatten(exception));
    }

    [Fact]
    public async Task Development_start_seeds_the_admin_and_the_doctor()
    {
        var connectionString = await postgres.CreateDatabaseAsync();
        await using var factory = new IdentityHostFactory(connectionString);

        factory.CreateClient();

        var users = await factory.CreateDbContext().Users.OrderBy(u => u.Email).ToListAsync(TestContext.Current.CancellationToken);
        Assert.Collection(
            users,
            admin =>
            {
                Assert.Equal("admin@hospital.local", admin.Email);
                Assert.Equal(Role.Admin, admin.Role);
                Assert.True(admin.IsActive);
                Assert.Equal(Language.En, admin.PreferredLanguage);
                Assert.NotEqual("Admin-Pass-1!", admin.PasswordHash);
                Assert.Equal(
                    PasswordVerificationResult.Success,
                    new PasswordHasher<User>().VerifyHashedPassword(admin, admin.PasswordHash, "Admin-Pass-1!"));
            },
            doctor =>
            {
                Assert.Equal("doctor@hospital.local", doctor.Email);
                Assert.Equal(Role.Doctor, doctor.Role);
                Assert.True(doctor.IsActive);
                Assert.Equal(
                    PasswordVerificationResult.Success,
                    new PasswordHasher<User>().VerifyHashedPassword(doctor, doctor.PasswordHash, "Doctor-Pass-1!"));
            });
    }

    [Fact]
    public async Task Development_start_without_a_seed_password_fails_and_creates_no_default_user()
    {
        var connectionString = await postgres.CreateDatabaseAsync();
        await using var factory = new IdentityHostFactory(connectionString, adminPassword: null);

        var exception = Assert.ThrowsAny<Exception>(() => factory.CreateClient());

        Assert.Contains("Seed:AdminPassword", Flatten(exception));
        Assert.Equal(0L, await ScalarAsync(connectionString, "SELECT count(*) FROM identity.\"Users\""));
    }

    [Fact]
    public async Task Non_development_start_does_not_seed()
    {
        var connectionString = await postgres.CreateDatabaseAsync();
        await using var factory = new IdentityHostFactory(connectionString, environment: "Production", adminPassword: null, doctorPassword: null);

        factory.CreateClient();

        Assert.Equal(0L, await ScalarAsync(connectionString, "SELECT count(*) FROM information_schema.tables WHERE table_schema = 'identity'"));
    }

    [Fact]
    public async Task Production_start_does_not_migrate()
    {
        var connectionString = await postgres.CreateDatabaseAsync();
        await using var factory = new IdentityHostFactory(connectionString, environment: "Production", adminPassword: null, doctorPassword: null);

        factory.CreateClient();

        Assert.Equal(0L, await ScalarAsync(connectionString, "SELECT count(*) FROM information_schema.schemata WHERE schema_name = 'identity'"));
    }

    [Fact]
    public async Task Saving_a_second_user_with_the_same_email_is_rejected()
    {
        var connectionString = await postgres.CreateDatabaseAsync();
        await using var factory = new IdentityHostFactory(connectionString);
        factory.CreateClient();
        var db = factory.CreateDbContext();
        db.Users.Add(User.Create("admin@hospital.local", "Other Admin", Role.Admin, Language.En, "hash").Value);

        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync(TestContext.Current.CancellationToken));
    }

    private static string Flatten(Exception exception)
    {
        var messages = new List<string>();
        for (var current = exception; current is not null; current = current.InnerException!)
        {
            messages.Add(current.Message);
            if (current.InnerException is null)
            {
                break;
            }
        }

        return string.Join(" | ", messages);
    }

    private static async Task<long> ScalarAsync(string connectionString, string sql)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = new NpgsqlCommand(sql, connection);
        return (long)(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
    }
}
