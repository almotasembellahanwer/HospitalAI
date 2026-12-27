using System.Net;
using System.Net.Http.Json;

namespace HospitalAI.Modules.Patients.Tests;

public sealed class PatientSearchFixture : IAsyncLifetime
{
    public ApiFixture Api { get; } = new();

    public async ValueTask InitializeAsync()
    {
        await Api.InitializeAsync();
        await AddAsync("Ali", "Hassan");
        await AddAsync("Mona", "Aziz");
        await AddAsync("Adam", "Aziz");
        await AddAsync("ليلى", "حداد");
        await AddAsync("Per%cent", "Under_score");
        for (var i = 0; i < 22; i++)
        {
            await AddAsync("Bulk", $"Zz{i:D2}");
        }
    }

    public ValueTask DisposeAsync() => Api.DisposeAsync();

    private async Task AddAsync(string firstName, string lastName) =>
        (await Api.Doctor.PostAsJsonAsync(
            new Uri("/api/patients", UriKind.Relative),
            new { firstName, lastName, dateOfBirth = "1990-03-04", sex = "Female" })).EnsureSuccessStatusCode();
}

public class PatientSearchTests(PatientSearchFixture fixture) : IClassFixture<PatientSearchFixture>
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("ali ha", "Ali Hassan")]
    [InlineData("HASSAN", "Ali Hassan")]
    [InlineData("  aziz ", "Adam Aziz,Mona Aziz")]
    [InlineData("ليلى", "ليلى حداد")]
    [InlineData("mrn-000001", "Ali Hassan")]
    [InlineData("000001", "Ali Hassan")]
    [InlineData("%", "Per%cent Under_score")]
    [InlineData("_", "Per%cent Under_score")]
    [InlineData("!", "")]
    [InlineData("\\", "")]
    [InlineData("nobody", "")]
    public async Task Search_matches_name_or_mrn_literally(string search, string expected)
    {
        var page = await GetAsync($"?search={Uri.EscapeDataString(search)}");

        Assert.Equal(expected, string.Join(',', page.Items.Select(p => $"{p.FirstName} {p.LastName}")));
        Assert.Equal(page.Items.Count, page.Total);
    }

    [Fact]
    public async Task Pages_hold_twenty_and_carry_the_filtered_total()
    {
        var first = await GetAsync("?search=bulk");
        var second = await GetAsync("?search=bulk&page=2");
        var beyond = await GetAsync("?search=bulk&page=3");

        Assert.Equal((20, 22, 20), (first.Items.Count, first.Total, first.PageSize));
        Assert.Equal((2, 22, 2), (second.Items.Count, second.Total, second.Page));
        Assert.Equal((0, 22), (beyond.Items.Count, beyond.Total));
        Assert.Equal(Enumerable.Range(0, 22).Select(i => $"Zz{i:D2}"), first.Items.Concat(second.Items).Select(p => p.LastName));
    }

    [Theory]
    [InlineData("")]
    [InlineData("?search=")]
    [InlineData("?search=%20%20")]
    public async Task A_blank_search_lists_everyone(string query) => Assert.Equal(27, (await GetAsync(query)).Total);

    [Theory]
    [InlineData("?page=0")]
    [InlineData("?page=-1")]
    [InlineData("?page=x")]
    [InlineData("?page=2147483647")]
    public async Task Invalid_pages_are_400(string query) =>
        Assert.Equal(HttpStatusCode.BadRequest, (await fixture.Api.Doctor.GetAsync(Url(query), Ct)).StatusCode);

    [Theory]
    [InlineData(100, HttpStatusCode.OK)]
    [InlineData(101, HttpStatusCode.BadRequest)]
    public async Task Search_text_is_limited(int length, HttpStatusCode expected) =>
        Assert.Equal(expected, (await fixture.Api.Doctor.GetAsync(Url($"?search={new string('a', length)}"), Ct)).StatusCode);

    [Fact]
    public async Task Only_doctors_can_list()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await fixture.Api.Anonymous.GetAsync(Url(""), Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await fixture.Api.Admin.GetAsync(Url(""), Ct)).StatusCode);
    }

    private async Task<PatientPage> GetAsync(string query) => (await fixture.Api.Doctor.GetFromJsonAsync<PatientPage>(Url(query), Ct))!;

    private static Uri Url(string query) => new($"/api/patients{query}", UriKind.Relative);

    private sealed record PatientPage(List<Item> Items, int Page, int PageSize, int Total);

    private sealed record Item(string FirstName, string LastName);
}
