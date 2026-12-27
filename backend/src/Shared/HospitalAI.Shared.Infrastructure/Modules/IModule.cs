using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace HospitalAI.Shared.Infrastructure.Modules;

public interface IModule
{
    string Id { get; }

    void ConfigureServices(IServiceCollection services, IConfiguration configuration);

    Task InitializeAsync(IServiceProvider services, CancellationToken cancellationToken);
}
