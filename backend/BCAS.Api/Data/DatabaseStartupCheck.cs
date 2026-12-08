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
        ("column AdmissionApplications.Curriculum", "SELECT COL_LENGTH(N'dbo.AdmissionApplications', N'Curriculum')"),
        ("column ScholarshipApplications.GradePeriod", "SELECT COL_LENGTH(N'dbo.ScholarshipApplications', N'GradePeriod')"),
        ("table dbo.ReportSchedule", "SELECT OBJECT_ID(N'dbo.ReportSchedule', N'U')"),
        ("column Users.TwoStepEnabled", "SELECT COL_LENGTH(N'dbo.Users', N'TwoStepEnabled')"),
        ("table dbo.RevokedTokens", "SELECT OBJECT_ID(N'dbo.RevokedTokens', N'U')"),
        ("column AdmissionApplications.StudentSignatureImage", "SELECT COL_LENGTH(N'dbo.AdmissionApplications', N'StudentSignatureImage')"),
        ("column ScholarshipApplications.ApplicantSignatureImage", "SELECT COL_LENGTH(N'dbo.ScholarshipApplications', N'ApplicantSignatureImage')"),
        ("table dbo.ExamPermitIssues", "SELECT OBJECT_ID(N'dbo.ExamPermitIssues', N'U')"),
        ("table dbo.ScholarshipLevelSlots", "SELECT OBJECT_ID(N'dbo.ScholarshipLevelSlots', N'U')"),
        ("table dbo.ExamScoreChanges", "SELECT OBJECT_ID(N'dbo.ExamScoreChanges', N'U')"),
        ("table dbo.ExamRequests", "SELECT OBJECT_ID(N'dbo.ExamRequests', N'U')"),
        ("table dbo.ScholarshipBenefitTiers", "SELECT OBJECT_ID(N'dbo.ScholarshipBenefitTiers', N'U')"),
        ("column ScholarshipApplications.LowestGrade", "SELECT COL_LENGTH(N'dbo.ScholarshipApplications', N'LowestGrade')"),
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

        // Score history: every time an exam score is recorded, corrected or released, one row says who, what and why.
        const string examScoreChanges = @"
IF OBJECT_ID(N'dbo.ExamScoreChanges', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.ExamScoreChanges
    (
        ChangeId        UNIQUEIDENTIFIER NOT NULL CONSTRAINT DF_ExamScoreChanges_ChangeId DEFAULT NEWID(),
        ApplicationId   UNIQUEIDENTIFIER NOT NULL,
        ExamType        NVARCHAR(20)     NOT NULL,
        Action          NVARCHAR(30)     NOT NULL,
        OldScore        DECIMAL(5,2)     NULL,
        NewScore        DECIMAL(5,2)     NULL,
        OldResult       NVARCHAR(10)     NULL,
        NewResult       NVARCHAR(10)     NULL,
        Reason          NVARCHAR(500)    NULL,
        ChangedByUserId UNIQUEIDENTIFIER NOT NULL,
        ChangedAt       DATETIME2(3)     NOT NULL CONSTRAINT DF_ExamScoreChanges_ChangedAt DEFAULT SYSUTCDATETIME(),
        CONSTRAINT PK_ExamScoreChanges PRIMARY KEY (ChangeId),
        CONSTRAINT FK_ExamScoreChanges_Users FOREIGN KEY (ChangedByUserId) REFERENCES dbo.Users (UserId)
    );
    CREATE INDEX IX_ExamScoreChanges_Application ON dbo.ExamScoreChanges (ApplicationId, ExamType, ChangedAt DESC);
END";

        // Applicants may ask for a retake or appeal a released result; the Admin decides.
        const string examRequests = @"
IF OBJECT_ID(N'dbo.ExamRequests', N'U') IS NULL AND OBJECT_ID(N'dbo.ExamResults', N'U') IS NOT NULL
BEGIN
    CREATE TABLE dbo.ExamRequests
    (
        RequestId       UNIQUEIDENTIFIER NOT NULL CONSTRAINT DF_ExamRequests_RequestId DEFAULT NEWID(),
        ApplicationId   UNIQUEIDENTIFIER NOT NULL,
        UserId          UNIQUEIDENTIFIER NOT NULL,
        ResultId        UNIQUEIDENTIFIER NOT NULL,
        RequestType     NVARCHAR(10)     NOT NULL,
        Reason          NVARCHAR(1000)   NOT NULL,
        Status          NVARCHAR(10)     NOT NULL CONSTRAINT DF_ExamRequests_Status DEFAULT N'Pending',
        DecisionNote    NVARCHAR(500)    NULL,
        DecidedByUserId UNIQUEIDENTIFIER NULL,
        DecidedAt       DATETIME2(3)     NULL,
        CreatedAt       DATETIME2(3)     NOT NULL CONSTRAINT DF_ExamRequests_CreatedAt DEFAULT SYSUTCDATETIME(),
        CONSTRAINT PK_ExamRequests PRIMARY KEY (RequestId),
        CONSTRAINT UQ_ExamRequests_Result UNIQUE (ResultId),
        CONSTRAINT FK_ExamRequests_Applications FOREIGN KEY (ApplicationId) REFERENCES dbo.AdmissionApplications (ApplicationId),
        CONSTRAINT FK_ExamRequests_Users FOREIGN KEY (UserId) REFERENCES dbo.Users (UserId),
        CONSTRAINT FK_ExamRequests_DecidedBy FOREIGN KEY (DecidedByUserId) REFERENCES dbo.Users (UserId),
        CONSTRAINT CK_ExamRequests_Type CHECK (RequestType IN (N'Retake', N'Appeal')),
        CONSTRAINT CK_ExamRequests_Status CHECK (Status IN (N'Pending', N'Approved', N'Rejected'))
    );
END";

        // The scholarship benefit table (types under each level), editable by the Admin.
        const string benefitTiers = @"
IF OBJECT_ID(N'dbo.ScholarshipBenefitTiers', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.ScholarshipBenefitTiers
    (
        TierId             INT           NOT NULL IDENTITY(1,1) CONSTRAINT PK_ScholarshipBenefitTiers PRIMARY KEY,
        Level              NVARCHAR(30)  NOT NULL,
        Name               NVARCHAR(100) NOT NULL,
        Benefit            NVARCHAR(300) NOT NULL,
        TuitionPercent     INT           NOT NULL,
        MinAverage         DECIMAL(5,2)  NOT NULL,
        GradePoint         DECIMAL(3,2)  NULL,
        LowestGradeAllowed DECIMAL(3,2)  NULL,
        Conditions         NVARCHAR(500) NULL,
        CONSTRAINT UQ_ScholarshipBenefitTiers_Name UNIQUE (Level, Name),
        CONSTRAINT CK_ScholarshipBenefitTiers_Level CHECK (Level IN (N'Grade 7', N'Grade 11', N'First Year College')),
        CONSTRAINT CK_ScholarshipBenefitTiers_Percent CHECK (TuitionPercent BETWEEN 0 AND 100)
    );

    -- The SY 2026-2027 scholarship form. Filled only when the table is first created, so later edits stay.
    INSERT INTO dbo.ScholarshipBenefitTiers (Level, Name, Benefit, TuitionPercent, MinAverage, GradePoint, LowestGradeAllowed, Conditions)
    VALUES
        (N'Grade 7', N'Diamond', N'100% off tuition & miscellaneous fees; free books', 100, 98, NULL, NULL, NULL),
        (N'Grade 7', N'Gold', N'100% off tuition fee', 100, 97, NULL, NULL, NULL),
        (N'Grade 7', N'Silver', N'50% off tuition fee', 50, 96, NULL, NULL, NULL),
        (N'Grade 7', N'Bronze', N'25% off tuition fee', 25, 95, NULL, NULL, NULL),
        (N'Grade 7', N'JRC Grant', N'20% off tuition fee', 20, 94, NULL, NULL, NULL),
        (N'Grade 7', N'RMC Grant', N'15% off tuition fee', 15, 93, NULL, NULL, NULL),
        (N'Grade 11', N'Diamond', N'100% off tuition & miscellaneous fees; free books', 100, 98, NULL, NULL, NULL),
        (N'Grade 11', N'Gold', N'100% off tuition fee', 100, 97, NULL, NULL, NULL),
        (N'Grade 11', N'Silver', N'50% off tuition fee', 50, 96, NULL, NULL, NULL),
        (N'Grade 11', N'Bronze', N'25% off tuition fee', 25, 95, NULL, NULL, NULL),
        (N'Grade 11', N'JRC Grant', N'20% off tuition fee', 20, 94, NULL, NULL, NULL),
        (N'Grade 11', N'RMC Grant', N'15% off tuition fee', 15, 93, NULL, NULL, NULL),
        (N'First Year College', N'Diamond', N'100% off tuition fee and other fees', 100, 95, 1.25, 1.75, N'no discipline case (until graduation while maintained)'),
        (N'First Year College', N'Gold', N'100% off tuition fee', 100, 94, 1.50, 2.00, N'no discipline case (until graduation while maintained)'),
        (N'First Year College', N'Silver', N'50% off tuition fee', 50, 93, 1.50, 2.25, N'no discipline case (until graduation while maintained)'),
        (N'First Year College', N'Bronze', N'25% off tuition fee', 25, 92, 1.50, 2.50, N'no discipline case (until graduation while maintained)');
END";

        // College scholarship applicants also give their lowest subject grade.
        const string scholarshipLowestGrade = @"
IF OBJECT_ID(N'dbo.ScholarshipApplications', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.ScholarshipApplications', N'LowestGrade') IS NULL
    ALTER TABLE dbo.ScholarshipApplications ADD LowestGrade DECIMAL(3,2) NULL;";

        // Optional number of scholarship places per level; no row means no limit.
        const string scholarshipLevelSlots = @"
IF OBJECT_ID(N'dbo.ScholarshipLevelSlots', N'U') IS NULL
    CREATE TABLE dbo.ScholarshipLevelSlots
    (
        Level      NVARCHAR(30) NOT NULL CONSTRAINT PK_ScholarshipLevelSlots PRIMARY KEY,
        TotalSlots INT          NOT NULL CONSTRAINT CK_ScholarshipLevelSlots_Total CHECK (TotalSlots >= 0)
    );";

        // Every exam permit ever issued, so retakes and rebookings are counted.
        const string examPermitIssues = @"
IF OBJECT_ID(N'dbo.ExamPermitIssues', N'U') IS NULL AND OBJECT_ID(N'dbo.ExamScheduleSelections', N'U') IS NOT NULL
BEGIN
    CREATE TABLE dbo.ExamPermitIssues
    (
        IssueId        INT              NOT NULL IDENTITY(1,1) CONSTRAINT PK_ExamPermitIssues PRIMARY KEY,
        UserId         UNIQUEIDENTIFIER NOT NULL,
        ExamType       NVARCHAR(20)     NOT NULL,
        PermitNumber   NVARCHAR(20)     NOT NULL,
        IssuedAt       DATETIME2(3)     NOT NULL CONSTRAINT DF_ExamPermitIssues_IssuedAt DEFAULT SYSUTCDATETIME(),
        IssuedByUserId UNIQUEIDENTIFIER NULL,
        CONSTRAINT FK_ExamPermitIssues_Users FOREIGN KEY (UserId) REFERENCES dbo.Users (UserId),
        CONSTRAINT FK_ExamPermitIssues_IssuedBy FOREIGN KEY (IssuedByUserId) REFERENCES dbo.Users (UserId)
    );

    -- Permits already out when the history starts count once each.
    EXEC (N'INSERT INTO dbo.ExamPermitIssues (UserId, ExamType, PermitNumber, IssuedAt, IssuedByUserId)
            SELECT UserId, ExamType, N''EP-'' + RIGHT(N''000000'' + CAST(ExamScheduleSelectionId AS NVARCHAR(10)), 6), PermitReleasedAt, PermitReleasedByUserId
            FROM dbo.ExamScheduleSelections WHERE IsPermitReleased = 1 AND PermitReleasedAt IS NOT NULL');
END";

        // Signatures drawn on screen (PNG data URLs).
        const string signatureImages = @"
IF OBJECT_ID(N'dbo.AdmissionApplications', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.AdmissionApplications', N'StudentSignatureImage') IS NULL
    ALTER TABLE dbo.AdmissionApplications ADD StudentSignatureImage NVARCHAR(MAX) NULL, GuardianSignatureImage NVARCHAR(MAX) NULL;
IF OBJECT_ID(N'dbo.ScholarshipApplications', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.ScholarshipApplications', N'ApplicantSignatureImage') IS NULL
    ALTER TABLE dbo.ScholarshipApplications ADD ApplicantSignatureImage NVARCHAR(MAX) NULL, GuardianSignatureImage NVARCHAR(MAX) NULL;";

        // Email verification, two-step sign-in and signed-out logins.
        const string accountSecurity = @"
IF OBJECT_ID(N'dbo.Users', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.Users', N'EmailVerifiedAt') IS NULL
BEGIN
    ALTER TABLE dbo.Users ADD EmailVerifiedAt DATETIME2(3) NULL;
    -- Accounts that already exist are trusted; only new applicants are asked for a code.
    EXEC (N'UPDATE dbo.Users SET EmailVerifiedAt = SYSUTCDATETIME()');
END
IF OBJECT_ID(N'dbo.Users', N'U') IS NOT NULL AND COL_LENGTH(N'dbo.Users', N'TwoStepEnabled') IS NULL
    ALTER TABLE dbo.Users ADD TwoStepEnabled BIT NOT NULL CONSTRAINT DF_Users_TwoStepEnabled DEFAULT (0);
IF OBJECT_ID(N'dbo.RevokedTokens', N'U') IS NULL
    CREATE TABLE dbo.RevokedTokens
    (
        TokenId   NVARCHAR(64) NOT NULL CONSTRAINT PK_RevokedTokens PRIMARY KEY,
        ExpiresAt DATETIME2(3) NOT NULL
    );";

        // How often the summary report is emailed to the Admins (one row).
        const string reportSchedule = @"
IF OBJECT_ID(N'dbo.ReportSchedule', N'U') IS NULL
    CREATE TABLE dbo.ReportSchedule
    (
        Id         INT          NOT NULL CONSTRAINT PK_ReportSchedule PRIMARY KEY CONSTRAINT CK_ReportSchedule_OneRow CHECK (Id = 1),
        Frequency  NVARCHAR(10) NOT NULL,
        LastSentAt DATETIME2(3) NULL
    );";

        // Payments are handled by accounting staff, so there is an Accounting role.
        const string accountingRole = @"
IF OBJECT_ID(N'dbo.Roles', N'U') IS NOT NULL AND NOT EXISTS (SELECT 1 FROM dbo.Roles WHERE RoleName = N'Accounting')
    INSERT INTO dbo.Roles (RoleName) VALUES (N'Accounting');";

        foreach (var (name, sql) in new[] { ("ExamResults.ReleasedAt", examResultsReleasedAt), ("ScholarshipExamResults.ReleasedAt", scholarshipExamResultsReleasedAt), ("table ExamScoreChanges", examScoreChanges), ("table ExamRequests", examRequests), ("table ScholarshipBenefitTiers", benefitTiers), ("ScholarshipApplications.LowestGrade", scholarshipLowestGrade), ("table ScholarshipLevelSlots", scholarshipLevelSlots), ("table ExamPermitIssues", examPermitIssues), ("signature image columns", signatureImages), ("two-step sign-in columns and RevokedTokens", accountSecurity), ("table ReportSchedule", reportSchedule), ("the Accounting role", accountingRole) })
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
            await MigrationRunner.ApplyAsync(connection, logger);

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
