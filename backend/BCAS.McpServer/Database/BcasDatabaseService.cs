using Microsoft.Data.SqlClient;
using System.Data;

namespace BCAS.McpServer.Database;

public partial class BcasDatabaseService
{
    private readonly IConfiguration _configuration;

    public BcasDatabaseService(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    // The connection string is not kept in any committed file. Set the environment variable
    // ConnectionStrings__BcasDb on the server (and on your machine, or in appsettings.Development.json, to run locally).
    private string ConnectionString =>
        _configuration.GetConnectionString("BcasDb") is { Length: > 0 } connectionString
            ? connectionString
            : throw new InvalidOperationException(
                "The BcasDb connection string is missing. Set the environment variable ConnectionStrings__BcasDb.");

    public async Task<DataTable> QueryAsync(string sql)
    {
        await using var connection = new SqlConnection(ConnectionString);

        await connection.OpenAsync();

        // Everything a query does is rolled back, so even a statement that slips past the checks in the
        // tool cannot change data.
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync();

        try
        {
            await using var command = new SqlCommand(sql, connection, transaction)
            {
                CommandTimeout = 30
            };

            await using var reader = await command.ExecuteReaderAsync();

            var table = new DataTable();
            table.Load(reader);

            return table;
        }
        finally
        {
            await transaction.RollbackAsync();
        }
    }

    public async Task<DataTable> GetTablesAsync()
    {
        const string sql = """
            SELECT
                TABLE_SCHEMA,
                TABLE_NAME
            FROM INFORMATION_SCHEMA.TABLES
            WHERE TABLE_TYPE = 'BASE TABLE'
            ORDER BY TABLE_SCHEMA, TABLE_NAME;
            """;

        return await QueryAsync(sql);
    }

    public async Task<DataTable> GetTableColumnsAsync(string tableName)
    {
        const string sql = """
            SELECT
                TABLE_SCHEMA,
                TABLE_NAME,
                COLUMN_NAME,
                DATA_TYPE,
                CHARACTER_MAXIMUM_LENGTH,
                IS_NULLABLE
            FROM INFORMATION_SCHEMA.COLUMNS
            WHERE TABLE_NAME = @TableName
            ORDER BY ORDINAL_POSITION;
            """;

        await using var connection = new SqlConnection(ConnectionString);

        await connection.OpenAsync();

        await using var command = new SqlCommand(sql, connection)
        {
            CommandTimeout = 30
        };

        command.Parameters.AddWithValue("@TableName", tableName);

        await using var reader = await command.ExecuteReaderAsync();

        var table = new DataTable();
        table.Load(reader);

        return table;
    }
    public async Task<DataTable> GetTableRelationshipsAsync(string tableName)
    {
        const string sql = """
            SELECT
                fk.name AS ForeignKeyName,
                parent_schema.name AS ParentSchema,
                parent_table.name AS ParentTable,
                parent_column.name AS ParentColumn,
                referenced_schema.name AS ReferencedSchema,
                referenced_table.name AS ReferencedTable,
                referenced_column.name AS ReferencedColumn
            FROM sys.foreign_keys fk
            INNER JOIN sys.foreign_key_columns fkc
                ON fk.object_id = fkc.constraint_object_id
            INNER JOIN sys.tables parent_table
                ON fkc.parent_object_id = parent_table.object_id
            INNER JOIN sys.schemas parent_schema
                ON parent_table.schema_id = parent_schema.schema_id
            INNER JOIN sys.columns parent_column
                ON fkc.parent_object_id = parent_column.object_id
                AND fkc.parent_column_id = parent_column.column_id
            INNER JOIN sys.tables referenced_table
                ON fkc.referenced_object_id = referenced_table.object_id
            INNER JOIN sys.schemas referenced_schema
                ON referenced_table.schema_id = referenced_schema.schema_id
            INNER JOIN sys.columns referenced_column
                ON fkc.referenced_object_id = referenced_column.object_id
                AND fkc.referenced_column_id = referenced_column.column_id
            WHERE parent_table.name = @TableName
            OR referenced_table.name = @TableName
            ORDER BY
                parent_schema.name,
                parent_table.name,
                fk.name;
            """;

        await using var connection = new SqlConnection(ConnectionString);

        await connection.OpenAsync();

        await using var command = new SqlCommand(sql, connection)
        {
            CommandTimeout = 30
        };

        command.Parameters.AddWithValue("@TableName", tableName);

        await using var reader = await command.ExecuteReaderAsync();

        var table = new DataTable();
        table.Load(reader);

        return table;
    }

    /// <summary>
    /// Creates the given test applicants (user, profile and a submitted
    /// application each) in a single transaction. A test user whose email
    /// already exists is skipped untouched. Any failure rolls everything back.
    /// </summary>
    public async Task<SeedTestApplicantsResult> SeedTestApplicantsAsync(
        IReadOnlyList<TestApplicantSeed> applicants)
    {
        const string findUserSql = """
            SELECT COUNT(1) FROM dbo.Users WHERE Email = @Email;
            """;

        const string applicantRoleSql = """
            SELECT COUNT(1) FROM dbo.Roles
            WHERE RoleId = 1 AND RoleName = N'Applicant';
            """;

        const string insertUserSql = """
            INSERT INTO dbo.Users
                (FirstName, LastName, Email, PasswordHash, RoleId)
            OUTPUT inserted.UserId
            VALUES
                (@FirstName, @LastName, @Email, @PasswordHash, 1);
            """;

        const string insertProfileSql = """
            INSERT INTO dbo.ApplicantProfiles
                (UserId, BirthDate, ContactNumber, AddressLine, City,
                 Province, PostalCode, IsBcasian)
            VALUES
                (@UserId, @BirthDate, @ContactNumber, @AddressLine, @City,
                 @Province, @PostalCode, 0);
            """;

        const string insertApplicationSql = """
            INSERT INTO dbo.AdmissionApplications
                (UserId, ApplicationType, CourseAppliedFor, PreviousSchool,
                 Status, YearLevel, AcademicYear)
            VALUES
                (@UserId, N'NewStudent', @CourseAppliedFor, @PreviousSchool,
                 N'Submitted', @YearLevel, @AcademicYear);
            """;

        await using var connection = new SqlConnection(ConnectionString);

        await connection.OpenAsync();

        await using var transaction =
            (SqlTransaction)await connection.BeginTransactionAsync();

        try
        {
            await using (var roleCommand = new SqlCommand(
                applicantRoleSql, connection, transaction))
            {
                if ((int)(await roleCommand.ExecuteScalarAsync())! == 0)
                {
                    throw new InvalidOperationException(
                        "RoleId 1 is not the Applicant role.");
                }
            }

            var users = 0;
            var profiles = 0;
            var applications = 0;
            var skipped = 0;

            foreach (var applicant in applicants)
            {
                await using (var findCommand = new SqlCommand(
                    findUserSql, connection, transaction))
                {
                    findCommand.Parameters.AddWithValue(
                        "@Email", applicant.Email);

                    if ((int)(await findCommand.ExecuteScalarAsync())! > 0)
                    {
                        skipped++;
                        continue;
                    }
                }

                Guid userId;

                await using (var userCommand = new SqlCommand(
                    insertUserSql, connection, transaction))
                {
                    userCommand.Parameters.AddWithValue(
                        "@FirstName", applicant.FirstName);
                    userCommand.Parameters.AddWithValue(
                        "@LastName", applicant.LastName);
                    userCommand.Parameters.AddWithValue(
                        "@Email", applicant.Email);
                    userCommand.Parameters.AddWithValue(
                        "@PasswordHash", applicant.PasswordHash);

                    userId = (Guid)(await userCommand.ExecuteScalarAsync())!;
                    users++;
                }

                await using (var profileCommand = new SqlCommand(
                    insertProfileSql, connection, transaction))
                {
                    profileCommand.Parameters.AddWithValue("@UserId", userId);
                    profileCommand.Parameters.Add(
                        new SqlParameter("@BirthDate", SqlDbType.Date)
                        {
                            Value = applicant.BirthDate
                        });
                    profileCommand.Parameters.AddWithValue(
                        "@ContactNumber", applicant.ContactNumber);
                    profileCommand.Parameters.AddWithValue(
                        "@AddressLine", applicant.AddressLine);
                    profileCommand.Parameters.AddWithValue(
                        "@City", applicant.City);
                    profileCommand.Parameters.AddWithValue(
                        "@Province", applicant.Province);
                    profileCommand.Parameters.AddWithValue(
                        "@PostalCode", applicant.PostalCode);

                    profiles += await profileCommand.ExecuteNonQueryAsync();
                }

                await using (var applicationCommand = new SqlCommand(
                    insertApplicationSql, connection, transaction))
                {
                    applicationCommand.Parameters.AddWithValue(
                        "@UserId", userId);
                    applicationCommand.Parameters.AddWithValue(
                        "@CourseAppliedFor", applicant.CourseAppliedFor);
                    applicationCommand.Parameters.AddWithValue(
                        "@PreviousSchool", applicant.PreviousSchool);
                    applicationCommand.Parameters.AddWithValue(
                        "@YearLevel", applicant.YearLevel);
                    applicationCommand.Parameters.AddWithValue(
                        "@AcademicYear", applicant.AcademicYear);

                    applications +=
                        await applicationCommand.ExecuteNonQueryAsync();
                }
            }

            await transaction.CommitAsync();

            return new SeedTestApplicantsResult(
                users, profiles, applications, skipped);
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }
}

public record TestApplicantSeed(
    string FirstName,
    string LastName,
    string Email,
    string PasswordHash,
    DateTime BirthDate,
    string ContactNumber,
    string AddressLine,
    string City,
    string Province,
    string PostalCode,
    string CourseAppliedFor,
    string PreviousSchool,
    string YearLevel,
    string AcademicYear);

public record SeedTestApplicantsResult(
    int UsersCreated,
    int ProfilesCreated,
    int ApplicationsCreated,
    int UsersSkipped);