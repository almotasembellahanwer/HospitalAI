using HospitalAI.Modules.Identity.Infrastructure;
using HospitalAI.Shared.Infrastructure.Cqrs;
using HospitalAI.Shared.Infrastructure.Modules;

var builder = WebApplication.CreateBuilder(args);

// RFC 9457 problem details for unhandled exceptions and empty error responses (404, 405, ...).
// Source: https://learn.microsoft.com/aspnet/core/fundamentals/error-handling-api
builder.Services.AddProblemDetails();
builder.Services.AddControllers();

var modules = builder.Services.AddModules(builder.Configuration, [new IdentityModule()]);

// Decorates handlers that are already registered, so it must stay after every module registration.
builder.Services.AddCqrsValidation();

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();

app.MapGet("/health", () => TypedResults.Ok(new { status = "ok" }));
app.MapControllers();

await app.InitializeModulesAsync(modules);

await app.RunAsync();

// Exposes the entry point to WebApplicationFactory<Program> in integration tests.
public partial class Program;
