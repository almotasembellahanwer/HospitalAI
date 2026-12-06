using HospitalAI.Shared.Infrastructure.Modules;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace HospitalAI.Shared.Tests.Modules;

public class ModuleExtensionsTests
{
    [Fact]
    public void AddModules_configures_every_module()
    {
        var first = new FakeModule("first");
        var second = new FakeModule("second");

        new ServiceCollection().AddModules(new ConfigurationBuilder().Build(), [first, second]);

        Assert.True(first.Configured);
        Assert.True(second.Configured);
    }

    [Fact]
    public void AddModules_rejects_the_same_module_twice()
    {
        var exception = Assert.Throws<InvalidOperationException>(() =>
            new ServiceCollection().AddModules(new ConfigurationBuilder().Build(), [new FakeModule("identity"), new FakeModule("Identity")]));

        Assert.Contains("identity", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    private sealed class FakeModule(string id) : IModule
    {
        public string Id => id;
        public bool Configured { get; private set; }

        public void ConfigureServices(IServiceCollection services, IConfiguration configuration) => Configured = true;

        public Task InitializeAsync(IServiceProvider services, IWebHostEnvironment environment, CancellationToken cancellationToken) =>
            Task.CompletedTask;
    }
}
