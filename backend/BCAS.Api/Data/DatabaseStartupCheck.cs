using Microsoft.Data.SqlClient;

namespace BCAS.Api.Data;

/// <summary>
/// Runs once at startup and says, in the console, which database this API is
/// talking to - and what is missing from it if it is out of date. The usual
/// way to hit this is starting the API outside the Development environment,
/// which silently falls back to the default connection string in
/// appsettings.json (a different server) instead of the developer's own
/// database; every query touching a newer column then fails with a bare
/// HTTP 500, which the login page can only report as "Login failed".
/// Reports problems loudly but never stops the app: deployments manage the
/// schema separately, and the database may legitimately still be starting.
/// </summary>
public static class DatabaseStartupCheck
{
    // One cheap probe per recent schema addition. Each returns non-NULL when
    // the object exists.
    private static readonly (string What, string Probe)[] Required =
    {
        ("column Users.IsSuperAdmin", "SELECT COL_LENGTH(N'dbo.Users', N'IsSuperAdmin')"),
        ("column AdmissionApplications.Department", "SELECT COL_LENGTH(N'dbo.AdmissionApplications', N'Department')"),
        ("columns ExamScheduleSelections.ExamType/ExamFee/InvoiceNumber", "SELECT CASE WHEN COL_LENGTH(N'dbo.ExamScheduleSelections', N'ExamType') IS NOT NULL AND COL_LENGTH(N'dbo.ExamScheduleSelections', N'ExamFee') IS NOT NULL AND COL_LENGTH(N'dbo.ExamScheduleSelections', N'InvoiceNumber') IS NOT NULL THEN 1 END"),
        ("columns ScholarshipApplications.LevelApplied/ConsentedAt", "SELECT CASE WHEN COL_LENGTH(N'dbo.ScholarshipApplications', N'LevelApplied') IS NOT NULL AND COL_LENGTH(N'dbo.ScholarshipApplications', N'ConsentedAt') IS NOT NULL THEN 1 END"),
        ("column ExamScheduleSelections.ExamStatus", "SELECT COL_LENGTH(N'dbo.ExamScheduleSelections', N'ExamStatus')"),
        ("columns AdmissionApplications.Sex/Siblings/StudentSignature", "SELECT CASE WHEN COL_LENGTH(N'dbo.AdmissionApplications', N'Sex') IS NOT NULL AND COL_LENGTH(N'dbo.AdmissionApplications', N'Siblings') IS NOT NULL AND COL_LENGTH(N'dbo.AdmissionApplications', N'StudentSignature') IS NOT NULL THEN 1 END"),
        ("columns AdmissionApplications.MotherMaidenName/YearLevel/AcademicTerm/AcademicYear", "SELECT CASE WHEN COL_LENGTH(N'dbo.AdmissionApplications', N'MotherMaidenName') IS NOT NULL AND COL_LENGTH(N'dbo.AdmissionApplications', N'YearLevel') IS NOT NULL AND COL_LENGTH(N'dbo.AdmissionApplications', N'AcademicTerm') IS NOT NULL AND COL_LENGTH(N'dbo.AdmissionApplications', N'AcademicYear') IS NOT NULL THEN 1 END"),
        ("table dbo.SchoolConfig", "SELECT OBJECT_ID(N'dbo.SchoolConfig', N'U')"),
        ("table dbo.ExamPayments", "SELECT OBJECT_ID(N'dbo.ExamPayments', N'U')"),
        ("table dbo.Notifications", "SELECT OBJECT_ID(N'dbo.Notifications', N'U')"),
        ("column ExamSchedules.Capacity", "SELECT COL_LENGTH(N'dbo.ExamSchedules', N'Capacity')"),
        ("column ExamResults.ReleasedAt", "SELECT COL_LENGTH(N'dbo.ExamResults', N'ReleasedAt')"),
        ("column ScholarshipExamResults.ReleasedAt", "SELECT COL_LENGTH(N'dbo.ScholarshipExamResults', N'ReleasedAt')"),
        ("tables dbo.ExamResults/InterviewSchedules", "SELECT CASE WHEN OBJECT_ID(N'dbo.ExamResults', N'U') IS NOT NULL AND OBJECT_ID(N'dbo.InterviewSchedules', N'U') IS NOT NULL THEN 1 END"),
        ("column AdmissionApplications.ApplicationSeq", "SELECT COL_LENGTH(N'dbo.AdmissionApplications', N'ApplicationSeq')"),
        ("tables dbo.ScholarshipExamResults/ScholarshipInterviewEvaluations", "SELECT CASE WHEN OBJECT_ID(N'dbo.ScholarshipExamResults', N'U') IS NOT NULL AND OBJECT_ID(N'dbo.ScholarshipInterviewEvaluations', N'U') IS NOT NULL THEN 1 END"),
        ("table dbo.Semesters", "SELECT OBJECT_ID(N'dbo.Semesters', N'U')"),
        ("table dbo.RoleBlockedFeatures", "SELECT OBJECT_ID(N'dbo.RoleBlockedFeatures', N'U')"),
        ("table dbo.SentReminders", "SELECT OBJECT_ID(N'dbo.SentReminders', N'U')"),
        ("view dbo.vw_ApplicantDepartments", "SELECT OBJECT_ID(N'dbo.vw_ApplicantDepartments', N'V')"),
    };

    /// <summary>
    /// Small additive changes the API applies to an older database itself, so shipping them does not depend on
    /// someone remembering to run schema.sql first. Each is idempotent, adds only a nullable column, and a failure
    /// is logged without stopping the app (the probe below then reports it as missing).
    /// </summary>
    private static async Task ApplyAdditiveUpgradesAsync(SqlConnection connection, ILogger logger)
    {
        // An exam score is recorded by the Evaluator and released by Support Staff. Results that predate the
        // column had already reached the applicant, so they are marked released.
        const string examResultsReleasedAt = @"
IF OBJECT_ID(N'dbo.ExamResults', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.ExamResults', N'ReleasedAt') IS NULL
BEGIN
    ALTER TABLE dbo.ExamResults ADD ReleasedAt DATETIME2(3) NULL;
    EXEC (N'UPDATE dbo.ExamResults SET ReleasedAt = RecordedAt WHERE ReleasedAt IS NULL');
END";

        // The scholarship exam works the same way: recorded first, released later. Older results had already reached the applicant.
        const string scholarshipExamResultsReleasedAt = @"
IF OBJECT_ID(N'dbo.ScholarshipExamResults', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.ScholarshipExamResults', N'ReleasedAt') IS NULL
BEGIN
    ALTER TABLE dbo.ScholarshipExamResults ADD ReleasedAt DATETIME2(3) NULL;
    EXEC (N'UPDATE dbo.ScholarshipExamResults SET ReleasedAt = RecordedAt WHERE ReleasedAt IS NULL');
END";

        // Payments are handled by accounting staff, so there is an Accounting role.
        const string accountingRole = @"
IF OBJECT_ID(N'dbo.Roles', N'U') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM dbo.Roles WHERE RoleName = N'Accounting')
    INSERT INTO dbo.Roles (RoleName) VALUES (N'Accounting');";

        foreach (var (name, sql) in new[] { ("ExamResults.ReleasedAt", examResultsReleasedAt), ("ScholarshipExamResults.ReleasedAt", scholarshipExamResultsReleasedAt), ("the Accounting role", accountingRole) })
        {
            try
            {
                await using var command = new SqlCommand(sql, connection);
                await command.ExecuteNonQueryAsync();
            }
            catch (SqlException ex)
            {
                logger.LogError("Could not add {Column} automatically ({Message}). Run database/schema.sql against this database.", name, ex.Message);
            }
        }
    }

    public static async Task RunAsync(IConfiguration configuration, IHostEnvironment environment, ILogger logger)
    {
        var connectionString = configuration.GetConnectionString("BcasDb");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            logger.LogError("No connection string 'BcasDb' is configured.");
            return;
        }

        // Only server and database name - never the credentials.
        var builder = new SqlConnectionStringBuilder(connectionString);
        var target = $"database '{builder.InitialCatalog}' on '{builder.DataSource}'";

        try
        {
            await using var connection = new SqlConnection(connectionString);
            await connection.OpenAsync();

            await ApplyAdditiveUpgradesAsync(connection, logger);

            var missing = new List<string>();
            foreach (var (what, probe) in Required)
            {
                await using var command = new SqlCommand(probe, connection);
                var result = await command.ExecuteScalarAsync();
                if (result is null || result is DBNull)
                {
                    missing.Add(what);
                }
            }

            if (missing.Count == 0)
            {
                logger.LogInformation("Using {Target} ({Environment} environment); schema is up to date.", target, environment.EnvironmentName);
                return;
            }

            logger.LogError(
                "Using {Target} ({Environment} environment), but it is missing: {Missing}. " +
                "Login and most screens will fail with HTTP 500 until this is fixed. " +
                "If this is not your development database, you most likely started the API outside the Development " +
                "environment - run it with the BCAS.Api launch profile (or set ASPNETCORE_ENVIRONMENT=Development). " +
                "Otherwise run database/schema.sql against this database.",
                target, environment.EnvironmentName, string.Join(", ", missing));
        }
        catch (SqlException ex)
        {
            logger.LogError(
                "Cannot connect to {Target} ({Environment} environment): {Message} " +
                "Check ConnectionStrings:BcasDb, that SQL Server is running, and that you started the API in the " +
                "environment you meant to (the BCAS.Api launch profile uses Development).",
                target, environment.EnvironmentName, ex.Message);
        }
    }
}
