using HospitalAI.Modules.Identity.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace HospitalAI.Modules.Identity.Tests;

public sealed class IdentityHostFactory(
    string connectionString,
    string environment = "Development",
    string? adminPassword = "Admin-Pass-1!",
    string? doctorPassword = "Doctor-Pass-1!") : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(environment);
        builder.UseSetting("ConnectionStrings:Default", connectionString);
        builder.UseSetting("AiJobs:RunWorker", "false");
        builder.UseSetting("VisitIndexing:Enabled", "false");
        builder.UseSetting("ConnectionStrings:Redis", "127.0.0.1:1,connectTimeout=100");
        if (adminPassword is not null)
        {
            builder.UseSetting("Seed:AdminPassword", adminPassword);
        }

        if (doctorPassword is not null)
        {
            builder.UseSetting("Seed:DoctorPassword", doctorPassword);
        }
    }

    public IdentityDbContext CreateDbContext() =>
        Services.CreateScope().ServiceProvider.GetRequiredService<IdentityDbContext>();
}
