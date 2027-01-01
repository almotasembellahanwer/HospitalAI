using HospitalAI.Modules.Patients.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace HospitalAI.Modules.Patients.Tests;

public sealed class PatientsHostFactory(string connectionString, string environment = "Development") : WebApplicationFactory<Program>
{
    public static readonly DateTimeOffset Now = new(2026, 6, 15, 12, 0, 0, TimeSpan.Zero);
    public static readonly DateOnly Today = new(2026, 6, 15);

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(environment);
        builder.UseSetting("ConnectionStrings:Default", connectionString);
        builder.UseSetting("AiJobs:RunWorker", "false");
        builder.UseSetting("VisitIndexing:Enabled", "false");
        builder.UseSetting("ConnectionStrings:Redis", "127.0.0.1:1,connectTimeout=100");
        builder.UseSetting("Seed:AdminPassword", "Admin-Pass-1!");
        builder.UseSetting("Seed:DoctorPassword", "Doctor-Pass-1!");
        builder.ConfigureTestServices(services => services.AddSingleton<TimeProvider>(new FixedTimeProvider(Now)));
    }

    public PatientsDbContext CreateDbContext() =>
        Services.CreateScope().ServiceProvider.GetRequiredService<PatientsDbContext>();
}
