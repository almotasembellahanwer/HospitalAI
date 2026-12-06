using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace HospitalAI.Shared.Infrastructure.Modules;

public interface IModule
{
    string Id { get; }

    void ConfigureServices(IServiceCollection services, IConfiguration configuration);

    Task InitializeAsync(IServiceProvider services, IWebHostEnvironment environment, CancellationToken cancellationToken);
}
