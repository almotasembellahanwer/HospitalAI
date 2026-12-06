using System.Net.Http.Json;
using Npgsql;

namespace HospitalAI.Modules.Patients.Tests;

public class PatientsStartupTests(PostgresFixture postgres) : IClassFixture<PostgresFixture>
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Development_start_creates_the_patients_schema_table_sequence_and_unique_mrn_index()
    {
        var connectionString = await postgres.CreateDatabaseAsync();
        await using var factory = new PatientsHostFactory(connectionString);

        factory.CreateClient();

        Assert.Equal(1L, await Scalar(connectionString, "SELECT count(*) FROM information_schema.tables WHERE table_schema = 'patients' AND table_name = 'Patients'"));
        Assert.Equal(1L, await Scalar(connectionString, "SELECT count(*) FROM information_schema.sequences WHERE sequence_schema = 'patients' AND sequence_name = 'mrn_seq'"));
        Assert.Equal(1L, await Scalar(connectionString, "SELECT count(*) FROM pg_indexes WHERE schemaname = 'patients' AND tablename = 'Patients' AND indexdef LIKE 'CREATE UNIQUE INDEX%(\"Mrn\")%'"));
    }

    [Fact]
    public async Task Second_start_applies_no_new_migration()
    {
        var connectionString = await postgres.CreateDatabaseAsync();
        await using (var first = new PatientsHostFactory(connectionString))
        {
            first.CreateClient();
        }

        await using var second = new PatientsHostFactory(connectionString);
        second.CreateClient();

        Assert.Equal(1L, await Scalar(connectionString, "SELECT count(*) FROM patients.\"__EFMigrationsHistory\""));
    }

    [Fact]
    public async Task Production_start_does_not_migrate_the_patients_schema()
    {
        var connectionString = await postgres.CreateDatabaseAsync();
        await using var factory = new PatientsHostFactory(connectionString, "Production");

        factory.CreateClient();

        Assert.Equal(0L, await Scalar(connectionString, "SELECT count(*) FROM information_schema.schemata WHERE schema_name = 'patients'"));
    }

    [Fact]
    public async Task Patients_schema_has_no_foreign_key_to_another_schema()
    {
        var connectionString = await postgres.CreateDatabaseAsync();
        await using var factory = new PatientsHostFactory(connectionString);
        factory.CreateClient();

        var crossSchema = await Scalar(
            connectionString,
            "SELECT count(*) FROM pg_constraint c JOIN pg_class t ON t.oid = c.conrelid JOIN pg_namespace n ON n.oid = t.relnamespace " +
            "JOIN pg_class r ON r.oid = c.confrelid JOIN pg_namespace rn ON rn.oid = r.relnamespace " +
            "WHERE c.contype = 'f' AND (n.nspname = 'patients' OR rn.nspname = 'patients') AND n.nspname <> rn.nspname");

        Assert.Equal(0L, crossSchema);
    }

    [Fact]
    public async Task Mrns_start_at_one_and_count_up_by_one()
    {
        var connectionString = await postgres.CreateDatabaseAsync();
        await using var factory = new PatientsHostFactory(connectionString);
        using var doctor = factory.CreateClient();
        (await doctor.PostAsJsonAsync(new Uri("/api/auth/login", UriKind.Relative), new { email = "doctor@hospital.local", password = "Doctor-Pass-1!" }, Ct)).EnsureSuccessStatusCode();

        for (var i = 0; i < 2; i++)
        {
            (await doctor.PostAsJsonAsync(
                new Uri("/api/patients", UriKind.Relative),
                new { firstName = "Sara", lastName = "Haddad", dateOfBirth = "1990-03-04", sex = "Female" },
                Ct)).EnsureSuccessStatusCode();
        }

        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand("SELECT \"Mrn\" FROM patients.\"Patients\" ORDER BY \"Mrn\"", connection);
        await using var reader = await command.ExecuteReaderAsync(Ct);
        var mrns = new List<string>();
        while (await reader.ReadAsync(Ct))
        {
            mrns.Add(reader.GetString(0));
        }

        Assert.Equal(["MRN-000001", "MRN-000002"], mrns);
    }

    [Fact]
    public async Task The_unique_index_rejects_a_duplicate_mrn()
    {
        var connectionString = await postgres.CreateDatabaseAsync();
        await using var factory = new PatientsHostFactory(connectionString);
        factory.CreateClient();
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(Ct);
        const string insert = "INSERT INTO patients.\"Patients\" (\"Id\",\"Mrn\",\"FirstName\",\"LastName\",\"DateOfBirth\",\"Sex\",\"Allergies\",\"ChronicConditions\",\"CreatedAt\") " +
            "VALUES (@id,'MRN-000001','a','b','1990-01-01','Male','{}','{}',now())";
        await using (var first = new NpgsqlCommand(insert, connection))
        {
            first.Parameters.AddWithValue("id", Guid.NewGuid());
            await first.ExecuteNonQueryAsync(Ct);
        }

        await using var second = new NpgsqlCommand(insert, connection);
        second.Parameters.AddWithValue("id", Guid.NewGuid());

        await Assert.ThrowsAsync<PostgresException>(() => second.ExecuteNonQueryAsync(Ct));
    }

    private static async Task<long> Scalar(string connectionString, string sql)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand(sql, connection);
        return (long)(await command.ExecuteScalarAsync(Ct))!;
    }
}
