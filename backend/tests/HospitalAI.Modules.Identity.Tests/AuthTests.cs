using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;

namespace HospitalAI.Modules.Identity.Tests;

public sealed class AuthTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>, IAsyncLifetime
{
    public const string AdminPassword = "Admin-Pass-1!";
    public const string DoctorPassword = "Doctor-Pass-1!";
    private const string AdminEmail = "admin@hospital.local";
    private const string DoctorEmail = "doctor@hospital.local";
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    private readonly MutableTimeProvider _time = new();
    private AuthHostFactory _factory = null!;

    public async ValueTask InitializeAsync() =>
        _factory = new AuthHostFactory(await postgres.CreateDatabaseAsync(), _time);

    public async ValueTask DisposeAsync() => await _factory.DisposeAsync();

    [Fact]
    public async Task Login_succeeds_sets_a_strict_http_only_cookie_and_returns_the_user()
    {
        using var client = _factory.CreateClient();

        var response = await Login(client, AdminEmail, AdminPassword);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var user = await ReadJson(response);
        Assert.Equal(AdminEmail, user.GetProperty("email").GetString());
        Assert.Equal("Admin", user.GetProperty("role").GetString());
        var cookie = SetCookie(response).ToLowerInvariant();
        Assert.Contains("httponly", cookie);
        Assert.Contains("samesite=strict", cookie);
        Assert.Contains("max-age=28800", cookie);
    }

    [Fact]
    public async Task Login_with_a_wrong_password_is_401_problem_details_without_a_cookie()
    {
        using var client = _factory.CreateClient();

        var response = await Login(client, AdminEmail, "wrong-password");

        await AssertProblem(response, HttpStatusCode.Unauthorized);
        Assert.False(response.Headers.Contains("Set-Cookie"));
    }

    [Fact]
    public async Task Login_with_an_unknown_email_returns_the_same_401_as_a_wrong_password()
    {
        using var client = _factory.CreateClient();

        var wrongPassword = await Login(client, AdminEmail, "wrong-password");
        var unknownEmail = await Login(client, "nobody@hospital.local", "wrong-password");

        await AssertProblem(unknownEmail, HttpStatusCode.Unauthorized);
        Assert.Equal(await ReadJson(wrongPassword, "detail"), await ReadJson(unknownEmail, "detail"));
        Assert.Equal(await ReadJson(wrongPassword, "code"), await ReadJson(unknownEmail, "code"));
    }

    [Fact]
    public async Task Login_of_an_inactive_user_is_401_without_a_cookie()
    {
        await Deactivate(DoctorEmail);
        using var client = _factory.CreateClient();

        var response = await Login(client, DoctorEmail, DoctorPassword);

        await AssertProblem(response, HttpStatusCode.Unauthorized);
        Assert.False(response.Headers.Contains("Set-Cookie"));
    }

    [Fact]
    public async Task Login_while_logged_in_replaces_the_session_with_the_new_user()
    {
        using var client = _factory.CreateClient();
        await Login(client, DoctorEmail, DoctorPassword);

        var second = await Login(client, AdminEmail, AdminPassword);

        Assert.Equal(HttpStatusCode.OK, second.StatusCode);
        var me = await ReadJson(await client.GetAsync(new Uri("/api/auth/me", UriKind.Relative), Ct));
        Assert.Equal(AdminEmail, me.GetProperty("email").GetString());
    }

    [Theory]
    [InlineData("", AdminPassword)]
    [InlineData(AdminEmail, "")]
    [InlineData("not-an-email", AdminPassword)]
    public async Task Login_with_empty_or_malformed_input_is_400_problem_details(string email, string password)
    {
        using var client = _factory.CreateClient();

        var response = await Login(client, email, password);

        await AssertProblem(response, HttpStatusCode.BadRequest);
        Assert.False(response.Headers.Contains("Set-Cookie"));
    }

    [Fact]
    public async Task Login_with_missing_fields_is_400()
    {
        using var client = _factory.CreateClient();

        var response = await client.PostAsync(new Uri("/api/auth/login", UriKind.Relative), Json("{}"), Ct);

        await AssertProblem(response, HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Login_with_an_email_over_the_maximum_length_is_400()
    {
        using var client = _factory.CreateClient();

        var response = await Login(client, new string('a', 250) + "@x.com", AdminPassword);

        await AssertProblem(response, HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Logout_is_204_and_the_next_me_is_401()
    {
        using var client = _factory.CreateClient();
        await Login(client, AdminEmail, AdminPassword);

        var logout = await client.PostAsync(new Uri("/api/auth/logout", UriKind.Relative), null, Ct);

        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
        var me = await client.GetAsync(new Uri("/api/auth/me", UriKind.Relative), Ct);
        await AssertProblem(me, HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Logout_when_not_logged_in_is_401()
    {
        using var client = _factory.CreateClient();

        var response = await client.PostAsync(new Uri("/api/auth/logout", UriKind.Relative), null, Ct);

        await AssertProblem(response, HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Second_logout_is_401()
    {
        using var client = _factory.CreateClient();
        await Login(client, AdminEmail, AdminPassword);
        await client.PostAsync(new Uri("/api/auth/logout", UriKind.Relative), null, Ct);

        var second = await client.PostAsync(new Uri("/api/auth/logout", UriKind.Relative), null, Ct);

        await AssertProblem(second, HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Logout_after_the_cookie_expired_is_401()
    {
        using var client = _factory.CreateClient();
        await Login(client, AdminEmail, AdminPassword);
        _time.Advance(TimeSpan.FromHours(9));

        var response = await client.PostAsync(new Uri("/api/auth/logout", UriKind.Relative), null, Ct);

        await AssertProblem(response, HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Me_returns_the_current_user()
    {
        using var client = _factory.CreateClient();
        await Login(client, DoctorEmail, DoctorPassword);

        var response = await client.GetAsync(new Uri("/api/auth/me", UriKind.Relative), Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var me = await ReadJson(response);
        Assert.NotEqual(Guid.Empty, me.GetProperty("id").GetGuid());
        Assert.Equal(DoctorEmail, me.GetProperty("email").GetString());
        Assert.Equal("Doctor User", me.GetProperty("fullName").GetString());
        Assert.Equal("Doctor", me.GetProperty("role").GetString());
        Assert.Equal("en", me.GetProperty("preferredLanguage").GetString());
    }

    [Fact]
    public async Task Me_without_a_cookie_is_401()
    {
        using var client = _factory.CreateClient();

        var response = await client.GetAsync(new Uri("/api/auth/me", UriKind.Relative), Ct);

        await AssertProblem(response, HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Me_with_a_tampered_cookie_is_401()
    {
        using var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        var cookie = await LoginCookie(client, AdminEmail, AdminPassword);

        var response = await SendWithCookie(client, cookie[..^4] + "AAAA");

        await AssertProblem(response, HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Me_with_an_expired_cookie_is_401()
    {
        using var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        var cookie = await LoginCookie(client, AdminEmail, AdminPassword);
        _time.Advance(TimeSpan.FromHours(9));

        var response = await SendWithCookie(client, cookie);

        await AssertProblem(response, HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Me_after_the_user_was_deactivated_is_401()
    {
        using var client = _factory.CreateClient();
        await Login(client, DoctorEmail, DoctorPassword);
        await Deactivate(DoctorEmail);

        var response = await client.GetAsync(new Uri("/api/auth/me", UriKind.Relative), Ct);

        await AssertProblem(response, HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Language_change_returns_204_and_persists_across_logout_and_login()
    {
        using var client = _factory.CreateClient();
        await Login(client, DoctorEmail, DoctorPassword);

        var put = await PutLanguage(client, """{"language":"ar"}""");
        await client.PostAsync(new Uri("/api/auth/logout", UriKind.Relative), null, Ct);
        await Login(client, DoctorEmail, DoctorPassword);

        Assert.Equal(HttpStatusCode.NoContent, put.StatusCode);
        var me = await ReadJson(await client.GetAsync(new Uri("/api/auth/me", UriKind.Relative), Ct));
        Assert.Equal("ar", me.GetProperty("preferredLanguage").GetString());
    }

    [Fact]
    public async Task Language_switches_from_en_to_ar_and_back()
    {
        using var client = _factory.CreateClient();
        await Login(client, DoctorEmail, DoctorPassword);

        foreach (var language in new[] { "ar", "en", "ar", "en" })
        {
            Assert.Equal(HttpStatusCode.NoContent, (await PutLanguage(client, $$"""{"language":"{{language}}"}""")).StatusCode);
            var me = await ReadJson(await client.GetAsync(new Uri("/api/auth/me", UriKind.Relative), Ct));
            Assert.Equal(language, me.GetProperty("preferredLanguage").GetString());
        }
    }

    [Fact]
    public async Task Language_set_to_the_same_value_is_204()
    {
        using var client = _factory.CreateClient();
        await Login(client, DoctorEmail, DoctorPassword);

        var response = await PutLanguage(client, """{"language":"en"}""");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Theory]
    [InlineData("""{"language":"fr"}""")]
    [InlineData("""{"language":""}""")]
    [InlineData("{}")]
    [InlineData("")]
    public async Task Language_with_an_invalid_or_missing_value_is_400(string body)
    {
        using var client = _factory.CreateClient();
        await Login(client, DoctorEmail, DoctorPassword);

        var response = await PutLanguage(client, body);

        await AssertProblem(response, HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Language_when_not_logged_in_is_401()
    {
        using var client = _factory.CreateClient();

        var response = await PutLanguage(client, """{"language":"ar"}""");

        await AssertProblem(response, HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Any_other_route_is_401_when_unauthenticated()
    {
        using var client = _factory.CreateClient();

        var response = await client.GetAsync(new Uri("/probe/any", UriKind.Relative), Ct);

        await AssertProblem(response, HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Health_stays_open_without_a_cookie()
    {
        using var client = _factory.CreateClient();

        var response = await client.GetAsync(new Uri("/health", UriKind.Relative), Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData(AdminEmail, AdminPassword, "/probe/admin", HttpStatusCode.OK)]
    [InlineData(AdminEmail, AdminPassword, "/probe/doctor", HttpStatusCode.Forbidden)]
    [InlineData(DoctorEmail, DoctorPassword, "/probe/doctor", HttpStatusCode.OK)]
    [InlineData(DoctorEmail, DoctorPassword, "/probe/admin", HttpStatusCode.Forbidden)]
    public async Task Role_policies_allow_the_matching_role_and_forbid_the_other(
        string email, string password, string route, HttpStatusCode expected)
    {
        using var client = _factory.CreateClient();
        await Login(client, email, password);

        var response = await client.GetAsync(new Uri(route, UriKind.Relative), Ct);

        Assert.Equal(expected, response.StatusCode);
        if (expected == HttpStatusCode.Forbidden)
        {
            await AssertProblem(response, HttpStatusCode.Forbidden);
        }
    }

    private static StringContent Json(string body) => new(body, Encoding.UTF8, "application/json");

    private static Task<HttpResponseMessage> Login(HttpClient client, string email, string password) =>
        client.PostAsJsonAsync(new Uri("/api/auth/login", UriKind.Relative), new { email, password }, Ct);

    private static Task<HttpResponseMessage> PutLanguage(HttpClient client, string body) =>
        client.PutAsync(new Uri("/api/auth/me/language", UriKind.Relative), Json(body), Ct);

    private static string SetCookie(HttpResponseMessage response) =>
        response.Headers.GetValues("Set-Cookie").Single();

    private static async Task<string> LoginCookie(HttpClient client, string email, string password) =>
        SetCookie(await Login(client, email, password)).Split(';')[0];

    private static Task<HttpResponseMessage> SendWithCookie(HttpClient client, string cookie)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, new Uri("/api/auth/me", UriKind.Relative));
        request.Headers.Add("Cookie", cookie);
        return client.SendAsync(request, Ct);
    }

    private static async Task<JsonElement> ReadJson(HttpResponseMessage response) =>
        await BufferedRead(response);

    private static async Task<JsonElement> BufferedRead(HttpResponseMessage response)
    {
        await response.Content.LoadIntoBufferAsync(Ct);
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct)).RootElement.Clone();
    }

    private static async Task<string?> ReadJson(HttpResponseMessage response, string property) =>
        (await ReadJson(response)).GetProperty(property).GetString();

    private static async Task AssertProblem(HttpResponseMessage response, HttpStatusCode status)
    {
        await response.Content.LoadIntoBufferAsync(Ct);
        Assert.Equal(status, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var body = await BufferedRead(response);
        Assert.Equal((int)status, body.GetProperty("status").GetInt32());
    }

    private async Task Deactivate(string email)
    {
        await using var db = _factory.CreateDbContext();
        await db.Users.Where(u => u.Email == email)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.IsActive, false), Ct);
    }
}
