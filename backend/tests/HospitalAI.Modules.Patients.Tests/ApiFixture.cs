using System.Net.Http.Json;

namespace HospitalAI.Modules.Patients.Tests;

public sealed class ApiFixture : IAsyncLifetime
{
    private readonly PostgresFixture _postgres = new();

    public PatientsHostFactory Factory { get; private set; } = null!;
    public HttpClient Doctor { get; private set; } = null!;
    public HttpClient Admin { get; private set; } = null!;
    public HttpClient Anonymous { get; private set; } = null!;

    public async ValueTask InitializeAsync()
    {
        await _postgres.InitializeAsync();
        Factory = new PatientsHostFactory(await _postgres.CreateDatabaseAsync());
        Doctor = await LoggedIn("doctor@hospital.local", "Doctor-Pass-1!");
        Admin = await LoggedIn("admin@hospital.local", "Admin-Pass-1!");
        Anonymous = Factory.CreateClient();
    }

    public async ValueTask DisposeAsync()
    {
        Doctor.Dispose();
        Admin.Dispose();
        Anonymous.Dispose();
        await Factory.DisposeAsync();
        await _postgres.DisposeAsync();
    }

    private async Task<HttpClient> LoggedIn(string email, string password)
    {
        var client = Factory.CreateClient();
        var response = await client.PostAsJsonAsync(new Uri("/api/auth/login", UriKind.Relative), new { email, password });
        response.EnsureSuccessStatusCode();
        return client;
    }
}
