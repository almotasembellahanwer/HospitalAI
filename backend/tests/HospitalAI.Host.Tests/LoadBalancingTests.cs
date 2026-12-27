using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace HospitalAI.Host.Tests;

public sealed class LoadBalancingTests(RateLimitFixture fixture) : IClassFixture<RateLimitFixture>, IDisposable
{
    private const string Doctor = "doctor@hospital.local";
    private const string ProxyAddress = "172.30.0.9";
    private const string ConnectionHeader = "Test-Connection-Address";
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;
    private readonly DirectoryInfo _keys = Directory.CreateTempSubdirectory("hospitalai-keys-");

    public void Dispose() => _keys.Delete(recursive: true);

    [Fact]
    public async Task A_sign_in_works_on_every_copy_that_shares_the_keys()
    {
        await using var first = Copy("shared");
        await using var second = Copy("shared");
        await using var stranger = Copy("other");
        using var login = await LoginAsync(first.CreateClient(), Doctor, RateLimitingTests.Password);
        var cookie = login.Headers.GetValues("Set-Cookie").Single().Split(';')[0];

        Assert.Equal(HttpStatusCode.OK, await MeAsync(second, cookie));
        Assert.Equal(HttpStatusCode.Unauthorized, await MeAsync(stranger, cookie));
    }

    [Fact]
    public async Task Clients_behind_the_load_balancer_are_limited_separately()
    {
        await using var host = Behind(fixture.CreateHost(fixture.NewRedis(), ("LoginPerAddressPerMinute", 2)));

        Assert.Equal(HttpStatusCode.Unauthorized, await TryLoginAsync(host, ProxyAddress, "203.0.113.1"));
        Assert.Equal(HttpStatusCode.Unauthorized, await TryLoginAsync(host, ProxyAddress, "203.0.113.1"));
        Assert.Equal(HttpStatusCode.TooManyRequests, await TryLoginAsync(host, ProxyAddress, "203.0.113.1"));
        Assert.Equal(HttpStatusCode.Unauthorized, await TryLoginAsync(host, ProxyAddress, "203.0.113.2"));
    }

    [Fact]
    public async Task A_forwarded_address_from_anywhere_else_is_ignored()
    {
        await using var host = Behind(fixture.CreateHost(fixture.NewRedis(), ("LoginPerAddressPerMinute", 2)));

        Assert.Equal(HttpStatusCode.Unauthorized, await TryLoginAsync(host, "198.51.100.7", "203.0.113.1"));
        Assert.Equal(HttpStatusCode.Unauthorized, await TryLoginAsync(host, "198.51.100.7", "203.0.113.2"));
        Assert.Equal(HttpStatusCode.TooManyRequests, await TryLoginAsync(host, "198.51.100.7", "203.0.113.3"));
    }

    [Fact]
    public async Task Prepare_only_sets_up_an_empty_production_database_and_exits()
    {
        var database = await fixture.NewDatabaseAsync();
        await PrepareAsync(database);
        await PrepareAsync(database);

        Assert.Single(_keys.GetFiles("key-*.xml"));
        await using var production = fixture.CreateHost(fixture.NewRedis()).WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Production");
            builder.UseSetting("ConnectionStrings:Default", database);
            builder.UseSetting("DataProtection:KeysPath", _keys.FullName);
        });
        using var login = await LoginAsync(production.CreateClient(), Doctor, RateLimitingTests.Password);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        Assert.Single(_keys.GetFiles("key-*.xml"));
    }

    private async Task PrepareAsync(string database)
    {
        var start = new ProcessStartInfo("dotnet")
        {
            ArgumentList = { Path.Combine(AppContext.BaseDirectory, "HospitalAI.Host.dll"), "--PrepareOnly=true" },
            WorkingDirectory = AppContext.BaseDirectory,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            Environment =
            {
                ["ASPNETCORE_ENVIRONMENT"] = "Production",
                ["ConnectionStrings__Default"] = database,
                ["ConnectionStrings__Redis"] = "127.0.0.1:1,connectTimeout=100",
                ["DataProtection__KeysPath"] = _keys.FullName,
                ["Seed__AdminPassword"] = RateLimitingTests.Password,
                ["Seed__DoctorPassword"] = RateLimitingTests.Password,
            },
        };
        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEndAsync(Ct);
        var errors = process.StandardError.ReadToEndAsync(Ct);
        await process.WaitForExitAsync(Ct).WaitAsync(TimeSpan.FromMinutes(1), Ct);
        Assert.True(process.ExitCode == 0, await output + await errors);
    }

    private WebApplicationFactory<Program> Copy(string keys) =>
        fixture.CreateHost(fixture.NewRedis()).WithWebHostBuilder(
            builder => builder.UseSetting("DataProtection:KeysPath", Path.Combine(_keys.FullName, keys)));

    private static WebApplicationFactory<Program> Behind(WebApplicationFactory<Program> host) =>
        host.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("LoadBalancer:TrustedNetwork", "172.30.0.0/24");
            builder.ConfigureTestServices(services => services.AddSingleton<IStartupFilter, ConnectionAddressFilter>());
        });

    private static async Task<HttpStatusCode> MeAsync(WebApplicationFactory<Program> host, string cookie)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/auth/me");
        request.Headers.Add("Cookie", cookie);
        using var client = host.CreateClient();
        return (await client.SendAsync(request, Ct)).StatusCode;
    }

    private static async Task<HttpStatusCode> TryLoginAsync(WebApplicationFactory<Program> host, string connection, string forwarded)
    {
        using var client = host.CreateClient();
        client.DefaultRequestHeaders.Add(ConnectionHeader, connection);
        client.DefaultRequestHeaders.Add("X-Forwarded-For", forwarded);
        return (await LoginAsync(client, $"{Guid.NewGuid():N}@hospital.local", "wrong")).StatusCode;
    }

    private static Task<HttpResponseMessage> LoginAsync(HttpClient client, string email, string password) =>
        client.PostAsJsonAsync(new Uri("/api/auth/login", UriKind.Relative), new { email, password }, Ct);

    private sealed class ConnectionAddressFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((context, following) =>
            {
                context.Connection.RemoteIpAddress = IPAddress.Parse(context.Request.Headers[ConnectionHeader].ToString());
                return following(context);
            });
            next(app);
        };
    }
}
