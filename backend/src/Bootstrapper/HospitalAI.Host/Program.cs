using HospitalAI.Host;
using HospitalAI.Host.Seeding;
using HospitalAI.Modules.Clinical.Infrastructure;
using HospitalAI.Modules.Copilot.Infrastructure;
using HospitalAI.Modules.Identity.Infrastructure;
using HospitalAI.Modules.Patients.Infrastructure;
using HospitalAI.Shared.Infrastructure.Cqrs;
using HospitalAI.Shared.Infrastructure.Modules;
using HospitalAI.Shared.Infrastructure.RateLimiting;
using HospitalAI.Shared.Infrastructure.Redis;

var builder = WebApplication.CreateBuilder(args);

// RFC 9457 problem details for unhandled exceptions and empty error responses (404, 405, ...).
// Source: https://learn.microsoft.com/aspnet/core/fundamentals/error-handling-api
builder.Services.AddProblemDetails();
builder.Services.AddControllers().AddApplicationPart(typeof(HospitalAI.Modules.Identity.Presentation.AuthController).Assembly)
    .AddApplicationPart(typeof(HospitalAI.Modules.Patients.Presentation.PatientsController).Assembly)
    .AddApplicationPart(typeof(HospitalAI.Modules.Clinical.Presentation.VisitsController).Assembly)
    .AddApplicationPart(typeof(HospitalAI.Modules.Copilot.Presentation.CopilotController).Assembly);

builder.Services.AddTelemetry(builder.Configuration);
builder.Services.AddLoadBalancing(builder.Configuration);
builder.Services.AddRedis(builder.Configuration);
builder.Services.AddSharedRateLimiting(builder.Configuration);
var modules = builder.Services.AddModules(builder.Configuration, [new IdentityModule(), new PatientsModule(), new ClinicalModule(), new CopilotModule()]);

// Decorates handlers that are already registered, so it must stay after every module registration.
builder.Services.AddCqrsValidation();

var app = builder.Build();

app.UseLoadBalancerHeaders();
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();

app.MapGet("/health", () => TypedResults.Ok(new { status = "ok" })).AllowAnonymous().DisableRateLimiting();
app.MapControllers();

var prepareOnly = app.Configuration.GetValue<bool>("PrepareOnly");
if (prepareOnly || app.Environment.IsDevelopment())
{
    await app.InitializeModulesAsync(modules);
    if (app.Configuration.GetValue<bool>("Seed:DemoData"))
    {
        await DemoDataSeeder.SeedAsync(app.Services, app.Lifetime.ApplicationStopping);
    }
}

if (prepareOnly)
{
    app.CreateSharedKeys();
    await app.DisposeAsync();
    return;
}

await app.RunAsync();

// Exposes the entry point to WebApplicationFactory<Program> in integration tests.
public partial class Program;
