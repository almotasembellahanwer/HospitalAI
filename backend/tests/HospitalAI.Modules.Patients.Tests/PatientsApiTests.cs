using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using HospitalAI.Modules.Patients.Contracts;
using Microsoft.Extensions.DependencyInjection;

namespace HospitalAI.Modules.Patients.Tests;

public sealed class PatientsApiTests(ApiFixture api) : IClassFixture<ApiFixture>
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;
    private static readonly Uri PatientsUri = new("/api/patients", UriKind.Relative);

    [Fact]
    public async Task Create_returns_201_with_the_id_and_a_location_and_get_returns_the_same_data()
    {
        var response = await api.Doctor.PostAsJsonAsync(PatientsUri, Valid(), Ct);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var id = (await ReadJson(response)).GetProperty("id").GetGuid();
        Assert.Equal($"/api/patients/{id}", response.Headers.Location!.ToString());

        var got = await api.Doctor.GetAsync(new Uri(response.Headers.Location.ToString(), UriKind.RelativeOrAbsolute), Ct);
        Assert.Equal(HttpStatusCode.OK, got.StatusCode);
        var body = await ReadJson(got);
        Assert.Equal(id, body.GetProperty("id").GetGuid());
        Assert.Matches(@"^MRN-\d{6}$", body.GetProperty("mrn").GetString());
        Assert.Equal("Sara", body.GetProperty("firstName").GetString());
        Assert.Equal("Haddad", body.GetProperty("lastName").GetString());
        Assert.Equal("1990-03-04", body.GetProperty("dateOfBirth").GetString());
        Assert.Equal("Female", body.GetProperty("sex").GetString());
        Assert.Equal("+962 79-123-4567", body.GetProperty("phone").GetString());
        Assert.Equal(["Penicillin", "Peanuts"], Strings(body, "allergies"));
        Assert.Equal(["Asthma"], Strings(body, "chronicConditions"));
        Assert.Equal(PatientsHostFactory.Now, body.GetProperty("createdAt").GetDateTimeOffset());
    }

    [Fact]
    public async Task Same_name_and_date_of_birth_twice_creates_two_patients_with_different_mrns()
    {
        var first = await CreateAndRead(Valid());
        var second = await CreateAndRead(Valid());

        Assert.NotEqual(first.GetProperty("mrn").GetString(), second.GetProperty("mrn").GetString());
        Assert.NotEqual(first.GetProperty("id").GetGuid(), second.GetProperty("id").GetGuid());
    }

    [Fact]
    public async Task Arabic_names_are_stored_and_returned_unchanged()
    {
        var body = await CreateAndRead(Valid(("firstName", "سارة"), ("lastName", "الحداد")));

        Assert.Equal("سارة", body.GetProperty("firstName").GetString());
        Assert.Equal("الحداد", body.GetProperty("lastName").GetString());
    }

    [Fact]
    public async Task Text_is_trimmed_before_storing()
    {
        var body = await CreateAndRead(Valid(
            ("firstName", "  Sara "),
            ("lastName", " Haddad  "),
            ("phone", "  1234567 "),
            ("allergies", new[] { "  Penicillin ", "Peanuts" }),
            ("chronicConditions", new[] { " Asthma  " })));

        Assert.Equal("Sara", body.GetProperty("firstName").GetString());
        Assert.Equal("Haddad", body.GetProperty("lastName").GetString());
        Assert.Equal("1234567", body.GetProperty("phone").GetString());
        Assert.Equal(["Penicillin", "Peanuts"], Strings(body, "allergies"));
        Assert.Equal(["Asthma"], Strings(body, "chronicConditions"));
    }

    [Theory]
    [InlineData(100, 100, true)]
    [InlineData(101, 100, false)]
    [InlineData(100, 101, false)]
    public async Task Name_length_limits_apply_at_100_characters(int firstLength, int lastLength, bool accepted)
    {
        var response = await api.Doctor.PostAsJsonAsync(
            PatientsUri, Valid(("firstName", new string('a', firstLength)), ("lastName", new string('b', lastLength))), Ct);

        Assert.Equal(accepted ? HttpStatusCode.Created : HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Name_length_limit_applies_after_trimming()
    {
        var response = await api.Doctor.PostAsJsonAsync(PatientsUri, Valid(("firstName", " " + new string('a', 100) + " ")), Ct);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Theory]
    [InlineData("firstName", null)]
    [InlineData("firstName", "")]
    [InlineData("firstName", "   ")]
    [InlineData("lastName", null)]
    [InlineData("lastName", "")]
    [InlineData("lastName", "   ")]
    [InlineData("dateOfBirth", null)]
    [InlineData("sex", null)]
    [InlineData("sex", "")]
    [InlineData("sex", " ")]
    public async Task Missing_or_blank_required_field_returns_400_naming_the_field(string field, string? value)
    {
        var response = await api.Doctor.PostAsJsonAsync(PatientsUri, Valid((field, value)), Ct);

        await AssertBadRequestNaming(response, field);
    }

    [Theory]
    [InlineData("firstName")]
    [InlineData("lastName")]
    [InlineData("dateOfBirth")]
    [InlineData("sex")]
    public async Task Omitted_required_field_returns_400_naming_the_field(string field)
    {
        var body = Valid();
        body.Remove(field);

        var response = await api.Doctor.PostAsJsonAsync(PatientsUri, body, Ct);

        await AssertBadRequestNaming(response, field);
    }

    [Theory]
    [InlineData("Male", true)]
    [InlineData("Female", true)]
    [InlineData("male", false)]
    [InlineData("FEMALE", false)]
    [InlineData("Other", false)]
    public async Task Sex_is_case_sensitive_and_only_male_or_female(string sex, bool accepted)
    {
        var response = await api.Doctor.PostAsJsonAsync(PatientsUri, Valid(("sex", sex)), Ct);

        Assert.Equal(accepted ? HttpStatusCode.Created : HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(-120, true)]
    public async Task Date_of_birth_boundaries_are_accepted(int yearsOffset, bool accepted)
    {
        var response = await api.Doctor.PostAsJsonAsync(PatientsUri, Valid(("dateOfBirth", Iso(PatientsHostFactory.Today.AddYears(yearsOffset)))), Ct);

        Assert.Equal(accepted ? HttpStatusCode.Created : HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Date_of_birth_tomorrow_returns_400()
    {
        var response = await api.Doctor.PostAsJsonAsync(PatientsUri, Valid(("dateOfBirth", Iso(PatientsHostFactory.Today.AddDays(1)))), Ct);

        await AssertBadRequestNaming(response, "dateOfBirth");
    }

    [Fact]
    public async Task Date_of_birth_120_years_and_one_day_ago_returns_400()
    {
        var response = await api.Doctor.PostAsJsonAsync(
            PatientsUri, Valid(("dateOfBirth", Iso(PatientsHostFactory.Today.AddYears(-120).AddDays(-1)))), Ct);

        await AssertBadRequestNaming(response, "dateOfBirth");
    }

    [Theory]
    [InlineData("1234567", true)]
    [InlineData("+962 79-123-4567", true)]
    [InlineData("12345678901234567890", true)]
    [InlineData("123456", false)]
    [InlineData("123456789012345678901", false)]
    [InlineData("12345ab", false)]
    [InlineData("123456#", false)]
    public async Task Phone_accepts_digits_plus_spaces_and_dashes_of_7_to_20_characters(string phone, bool accepted)
    {
        var response = await api.Doctor.PostAsJsonAsync(PatientsUri, Valid(("phone", phone)), Ct);

        Assert.Equal(accepted ? HttpStatusCode.Created : HttpStatusCode.BadRequest, response.StatusCode);
        if (!accepted)
        {
            await AssertBadRequestNaming(response, "phone");
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Missing_or_blank_phone_is_stored_as_none(string? phone)
    {
        var body = await CreateAndRead(Valid(("phone", phone)));

        Assert.Equal(JsonValueKind.Null, body.GetProperty("phone").ValueKind);
    }

    [Fact]
    public async Task Omitted_phone_and_lists_are_stored_as_none_and_empty_lists()
    {
        var request = Valid();
        request.Remove("phone");
        request.Remove("allergies");
        request.Remove("chronicConditions");

        var body = await CreateAndRead(request);

        Assert.Equal(JsonValueKind.Null, body.GetProperty("phone").ValueKind);
        Assert.Empty(Strings(body, "allergies"));
        Assert.Empty(Strings(body, "chronicConditions"));
    }

    [Fact]
    public async Task Null_and_empty_lists_are_stored_as_empty_lists()
    {
        var body = await CreateAndRead(Valid(("allergies", null), ("chronicConditions", Array.Empty<string>())));

        Assert.Empty(Strings(body, "allergies"));
        Assert.Empty(Strings(body, "chronicConditions"));
    }

    [Fact]
    public async Task Repeated_list_items_are_kept_as_given()
    {
        var body = await CreateAndRead(Valid(("allergies", new[] { "Dust", "Dust" })));

        Assert.Equal(["Dust", "Dust"], Strings(body, "allergies"));
    }

    [Theory]
    [InlineData("allergies")]
    [InlineData("chronicConditions")]
    public async Task Lists_accept_20_items_of_100_characters_and_reject_21_items_or_101_characters(string field)
    {
        var accepted = await api.Doctor.PostAsJsonAsync(
            PatientsUri, Valid((field, Enumerable.Repeat(new string('x', 100), 20).ToArray())), Ct);
        var tooMany = await api.Doctor.PostAsJsonAsync(
            PatientsUri, Valid((field, Enumerable.Repeat("x", 21).ToArray())), Ct);
        var tooLong = await api.Doctor.PostAsJsonAsync(
            PatientsUri, Valid((field, new[] { new string('x', 101) })), Ct);

        Assert.Equal(HttpStatusCode.Created, accepted.StatusCode);
        await AssertBadRequestNaming(tooMany, field);
        await AssertBadRequestNaming(tooLong, field);
    }

    [Theory]
    [InlineData("allergies")]
    [InlineData("chronicConditions")]
    public async Task Blank_or_null_list_items_return_400(string field)
    {
        var blank = await api.Doctor.PostAsJsonAsync(PatientsUri, Valid((field, new[] { "ok", "  " })), Ct);
        var nullItem = await api.Doctor.PostAsJsonAsync(PatientsUri, Valid((field, new string?[] { "ok", null })), Ct);

        await AssertBadRequestNaming(blank, field);
        await AssertBadRequestNaming(nullItem, field);
    }

    [Theory]
    [InlineData("")]
    [InlineData("{")]
    [InlineData("not json")]
    [InlineData("{\"dateOfBirth\":\"not-a-date\",\"firstName\":\"a\",\"lastName\":\"b\",\"sex\":\"Male\"}")]
    [InlineData("{\"dateOfBirth\":\"1990-01-01\",\"firstName\":\"a\",\"lastName\":\"b\",\"sex\":1}")]
    [InlineData("{\"dateOfBirth\":\"1990-01-01\",\"firstName\":\"a\",\"lastName\":\"b\",\"sex\":\"Male\",\"allergies\":\"Dust\"}")]
    public async Task Empty_malformed_or_wrongly_typed_body_returns_400_problem_details(string body)
    {
        var response = await api.Doctor.PostAsync(PatientsUri, new StringContent(body, Encoding.UTF8, "application/json"), Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Several_invalid_fields_are_all_listed_in_one_400()
    {
        var response = await api.Doctor.PostAsJsonAsync(
            PatientsUri, Valid(("firstName", ""), ("lastName", ""), ("sex", "x"), ("phone", "abc"), ("dateOfBirth", Iso(PatientsHostFactory.Today.AddDays(1)))), Ct);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var errors = (await ReadJson(response)).GetProperty("errors");
        foreach (var field in new[] { "firstName", "lastName", "sex", "phone", "dateOfBirth" })
        {
            Assert.True(HasError(errors, field), field);
        }
    }

    [Fact]
    public async Task Unknown_extra_json_fields_are_ignored()
    {
        var response = await api.Doctor.PostAsJsonAsync(PatientsUri, Valid(("mrn", "MRN-999999"), ("extra", 1)), Ct);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var id = (await ReadJson(response)).GetProperty("id").GetGuid();
        var body = await ReadJson(await api.Doctor.GetAsync(new Uri($"/api/patients/{id}", UriKind.Relative), Ct));
        Assert.NotEqual("MRN-999999", body.GetProperty("mrn").GetString());
    }

    [Fact]
    public async Task Parallel_creates_get_different_mrns()
    {
        var responses = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => api.Doctor.PostAsJsonAsync(PatientsUri, Valid(), Ct)));

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.Created, r.StatusCode));
        var ids = await Task.WhenAll(responses.Select(async r => (await ReadJson(r)).GetProperty("id").GetGuid()));
        var mrns = await Task.WhenAll(ids.Select(async id =>
            (await ReadJson(await api.Doctor.GetAsync(new Uri($"/api/patients/{id}", UriKind.Relative), Ct))).GetProperty("mrn").GetString()));
        Assert.Equal(10, mrns.Distinct().Count());
    }

    [Fact]
    public async Task Patient_with_no_phone_and_empty_lists_is_returned_with_null_and_empty_arrays()
    {
        var created = await CreateAndRead(Valid(("phone", null), ("allergies", Array.Empty<string>()), ("chronicConditions", Array.Empty<string>())));

        Assert.Equal(JsonValueKind.Null, created.GetProperty("phone").ValueKind);
        Assert.Equal(JsonValueKind.Array, created.GetProperty("allergies").ValueKind);
        Assert.Equal(JsonValueKind.Array, created.GetProperty("chronicConditions").ValueKind);
    }

    [Fact]
    public async Task Get_unknown_id_returns_404_problem_details()
    {
        var response = await api.Doctor.GetAsync(new Uri($"/api/patients/{Guid.NewGuid()}", UriKind.Relative), Ct);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Get_with_an_id_that_is_not_a_guid_returns_404()
    {
        var response = await api.Doctor.GetAsync(new Uri("/api/patients/not-a-guid", UriKind.Relative), Ct);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Without_a_cookie_every_route_returns_401_problem_details()
    {
        var post = await api.Anonymous.PostAsJsonAsync(PatientsUri, Valid(), Ct);
        var invalid = await api.Anonymous.PostAsync(PatientsUri, new StringContent("{", Encoding.UTF8, "application/json"), Ct);
        var get = await api.Anonymous.GetAsync(new Uri($"/api/patients/{Guid.NewGuid()}", UriKind.Relative), Ct);

        foreach (var response in new[] { post, invalid, get })
        {
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        }
    }

    [Fact]
    public async Task Admin_gets_403_problem_details_on_every_route_even_with_an_invalid_body()
    {
        var post = await api.Admin.PostAsJsonAsync(PatientsUri, Valid(), Ct);
        var invalid = await api.Admin.PostAsJsonAsync(PatientsUri, Valid(("firstName", ""), ("sex", "x")), Ct);
        var malformed = await api.Admin.PostAsync(PatientsUri, new StringContent("{", Encoding.UTF8, "application/json"), Ct);
        var get = await api.Admin.GetAsync(new Uri($"/api/patients/{Guid.NewGuid()}", UriKind.Relative), Ct);

        foreach (var response in new[] { post, invalid, malformed, get })
        {
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
            Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        }
    }

    [Fact]
    public async Task Clinical_context_returns_only_age_sex_allergies_and_conditions()
    {
        var dateOfBirth = Iso(PatientsHostFactory.Today.AddYears(-30).AddDays(1));
        var created = await CreateAndRead(Valid(("dateOfBirth", dateOfBirth), ("sex", "Male")));

        var module = Module();
        var result = await module.GetClinicalContextAsync(created.GetProperty("id").GetGuid(), Ct);

        Assert.True(result.IsSuccess);
        Assert.Equal(new ClinicalContextDto(29, "Male", ["Penicillin", "Peanuts"], ["Asthma"]).AgeYears, result.Value.AgeYears);
        Assert.Equal("Male", result.Value.Sex);
        Assert.Equal(["Penicillin", "Peanuts"], result.Value.Allergies);
        Assert.Equal(["Asthma"], result.Value.ChronicConditions);
    }

    [Fact]
    public async Task Clinical_context_with_no_allergies_or_conditions_has_empty_lists()
    {
        var created = await CreateAndRead(Valid(("allergies", Array.Empty<string>()), ("chronicConditions", Array.Empty<string>())));

        var result = await Module().GetClinicalContextAsync(created.GetProperty("id").GetGuid(), Ct);

        Assert.Empty(result.Value.Allergies);
        Assert.Empty(result.Value.ChronicConditions);
    }

    [Fact]
    public async Task Clinical_context_for_an_unknown_id_is_a_not_found_result()
    {
        var result = await Module().GetClinicalContextAsync(Guid.NewGuid(), Ct);

        Assert.False(result.IsSuccess);
        Assert.Equal(HospitalAI.Shared.Kernel.ErrorType.NotFound, result.Error!.Type);
    }

    private IPatientsModule Module() =>
        api.Factory.Services.CreateScope().ServiceProvider.GetRequiredService<IPatientsModule>();

    private static Dictionary<string, object?> Valid(params (string Key, object? Value)[] overrides)
    {
        var body = new Dictionary<string, object?>
        {
            ["firstName"] = "Sara",
            ["lastName"] = "Haddad",
            ["dateOfBirth"] = "1990-03-04",
            ["sex"] = "Female",
            ["phone"] = "+962 79-123-4567",
            ["allergies"] = new[] { "Penicillin", "Peanuts" },
            ["chronicConditions"] = new[] { "Asthma" },
        };
        foreach (var (key, value) in overrides)
        {
            body[key] = value;
        }

        return body;
    }

    private async Task<JsonElement> CreateAndRead(Dictionary<string, object?> request)
    {
        var response = await api.Doctor.PostAsJsonAsync(PatientsUri, request, Ct);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var id = (await ReadJson(response)).GetProperty("id").GetGuid();
        var got = await api.Doctor.GetAsync(new Uri($"/api/patients/{id}", UriKind.Relative), Ct);
        return await ReadJson(got);
    }

    private static string Iso(DateOnly date) => date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    private static string[] Strings(JsonElement body, string property) =>
        [.. body.GetProperty(property).EnumerateArray().Select(e => e.GetString()!)];

    private static async Task<JsonElement> ReadJson(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct)).RootElement.Clone();

    private static bool HasError(JsonElement errors, string field) =>
        errors.EnumerateObject().Any(p => p.Name.StartsWith(field, StringComparison.OrdinalIgnoreCase));

    private static async Task AssertBadRequestNaming(HttpResponseMessage response, string field)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        var errors = (await ReadJson(response)).GetProperty("errors");
        Assert.True(HasError(errors, field), $"expected an error for {field}: {errors}");
    }
}
