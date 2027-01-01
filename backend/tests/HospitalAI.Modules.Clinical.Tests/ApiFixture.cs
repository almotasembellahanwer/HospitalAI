using System.Net.Http.Json;
using HospitalAI.Modules.Identity.Domain;
using HospitalAI.Modules.Identity.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace HospitalAI.Modules.Clinical.Tests;

public sealed class ClinicalHostFactory(string connectionString) : WebApplicationFactory<Program>
{
    public static readonly DateTimeOffset Now = new(2026, 6, 15, 12, 0, 0, TimeSpan.Zero);

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("ConnectionStrings:Default", connectionString);
        builder.UseSetting("AiJobs:RunWorker", "false");
        builder.UseSetting("VisitIndexing:Enabled", "false");
        builder.UseSetting("ConnectionStrings:Redis", "127.0.0.1:1,connectTimeout=100");
        builder.UseSetting("Seed:AdminPassword", "Admin-Pass-1!");
        builder.UseSetting("Seed:DoctorPassword", "Doctor-Pass-1!");
        builder.ConfigureTestServices(services => services.AddSingleton<TimeProvider>(new FixedTimeProvider(Now)));
    }
}

public sealed class ApiFixture : IAsyncLifetime
{
    private const string OtherDoctorEmail = "other@hospital.local";
    private readonly PostgresFixture _postgres = new();

    public string ConnectionString { get; private set; } = null!;
    public ClinicalHostFactory Factory { get; private set; } = null!;
    public HttpClient Doctor { get; private set; } = null!;
    public HttpClient OtherDoctor { get; private set; } = null!;
    public HttpClient Admin { get; private set; } = null!;
    public HttpClient Anonymous { get; private set; } = null!;

    public async ValueTask InitializeAsync()
    {
        await _postgres.InitializeAsync();
        ConnectionString = await _postgres.CreateDatabaseAsync();
        Factory = new ClinicalHostFactory(ConnectionString);
        Anonymous = Factory.CreateClient();
        await AddOtherDoctorAsync();
        Doctor = await LoggedIn("doctor@hospital.local", "Doctor-Pass-1!");
        OtherDoctor = await LoggedIn(OtherDoctorEmail, "Doctor-Pass-1!");
        Admin = await LoggedIn("admin@hospital.local", "Admin-Pass-1!");
    }

    public async ValueTask DisposeAsync()
    {
        Doctor.Dispose();
        OtherDoctor.Dispose();
        Admin.Dispose();
        Anonymous.Dispose();
        await Factory.DisposeAsync();
        await _postgres.DisposeAsync();
    }

    // There is no user management API yet, so the second doctor reuses the seeded doctor's password hash.
    private async Task AddOtherDoctorAsync()
    {
        await using var scope = Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var hash = await db.Users.Where(u => u.Email == "doctor@hospital.local").Select(u => u.PasswordHash).SingleAsync();
        db.Users.Add(User.Create(OtherDoctorEmail, "Other Doctor", Role.Doctor, Language.En, hash).Value);
        await db.SaveChangesAsync();
    }

    private async Task<HttpClient> LoggedIn(string email, string password)
    {
        var client = Factory.CreateClient();
        var response = await client.PostAsJsonAsync(new Uri("/api/auth/login", UriKind.Relative), new { email, password });
        response.EnsureSuccessStatusCode();
        return client;
    }
}
