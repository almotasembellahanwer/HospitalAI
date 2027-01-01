using HospitalAI.Modules.Identity.Infrastructure;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace HospitalAI.Modules.Identity.Tests;

public sealed class AuthHostFactory(
    string connectionString, MutableTimeProvider time, string redis = "127.0.0.1:1,connectTimeout=100") : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("ConnectionStrings:Default", connectionString);
        builder.UseSetting("AiJobs:RunWorker", "false");
        builder.UseSetting("VisitIndexing:Enabled", "false");
        builder.UseSetting("ConnectionStrings:Redis", redis);
        builder.UseSetting("Seed:AdminPassword", AuthTests.AdminPassword);
        builder.UseSetting("Seed:DoctorPassword", AuthTests.DoctorPassword);
        builder.ConfigureTestServices(services =>
        {
            services.AddControllers().AddApplicationPart(typeof(ProbeController).Assembly);
            services.Configure<CookieAuthenticationOptions>(CookieAuthenticationDefaults.AuthenticationScheme, options => options.TimeProvider = time);
        });
    }

    public IdentityDbContext CreateDbContext() =>
        Services.CreateScope().ServiceProvider.GetRequiredService<IdentityDbContext>();
}
