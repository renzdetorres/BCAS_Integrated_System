using System.Data;
using BCAS.Api.Models;
using Microsoft.Data.SqlClient;

namespace BCAS.Api.Data;

/// <summary>Year-by-year figures, and the schedule of the emailed summary.</summary>
public interface IReportSummaryRepository
{
    /// <summary>One row per school year (June to May), newest first.</summary>
    Task<IReadOnlyList<YearComparisonRow>> GetByYearAsync(CancellationToken cancellationToken = default);

    Task<ReportScheduleResponse> GetScheduleAsync(CancellationToken cancellationToken = default);

    Task SetScheduleAsync(string frequency, CancellationToken cancellationToken = default);

    /// <summary>Marks the summary as sent now. False when someone else already did since <paramref name="previous"/>.</summary>
    Task<bool> ClaimSendAsync(DateTime? previous, CancellationToken cancellationToken = default);
}

public class ReportSummaryRepository : IReportSummaryRepository
{
    private readonly IDbConnectionFactory _connectionFactory;

    public ReportSummaryRepository(IDbConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory;
    }

    public async Task<IReadOnlyList<YearComparisonRow>> GetByYearAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync(cancellationToken);

        // A school year starts in June, so dates are moved back five months before taking the year.
        const string sql = @"
WITH a AS (
    SELECT YEAR(DATEADD(MONTH, -5, SubmittedAt)) AS StartYear,
           COUNT(*) AS Applications,
           SUM(CASE WHEN Status = N'Approved' THEN 1 ELSE 0 END) AS Approved,
           COUNT(p.ApplicationId) AS PassedExam
    FROM dbo.AdmissionApplications x
    LEFT JOIN (SELECT DISTINCT ApplicationId FROM dbo.ExamResults WHERE Result = N'Passed' AND ReleasedAt IS NOT NULL) p
        ON p.ApplicationId = x.ApplicationId
    GROUP BY YEAR(DATEADD(MONTH, -5, SubmittedAt))
), s AS (
    SELECT YEAR(DATEADD(MONTH, -5, SubmittedAt)) AS StartYear,
           COUNT(*) AS ScholarshipApplicants,
           SUM(CASE WHEN Status = N'Approved' THEN 1 ELSE 0 END) AS Grantees
    FROM dbo.ScholarshipApplications
    GROUP BY YEAR(DATEADD(MONTH, -5, SubmittedAt))
)
SELECT COALESCE(a.StartYear, s.StartYear) AS StartYear,
       ISNULL(a.Applications, 0), ISNULL(a.PassedExam, 0), ISNULL(a.Approved, 0), ISNULL(s.ScholarshipApplicants, 0), ISNULL(s.Grantees, 0)
FROM a
FULL OUTER JOIN s ON s.StartYear = a.StartYear
ORDER BY StartYear DESC;";

        await using var command = new SqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);

        var rows = new List<YearComparisonRow>();
        while (await reader.ReadAsync(cancellationToken))
        {
            var year = reader.GetInt32(0);
            rows.Add(new YearComparisonRow
            {
                SchoolYear = $"{year}-{year + 1}",
                AdmissionApplications = reader.GetInt32(1),
                PassedExam = reader.GetInt32(2),
                Approved = reader.GetInt32(3),
                ScholarshipApplicants = reader.GetInt32(4),
                ScholarshipGrantees = reader.GetInt32(5),
            });
        }

        return rows;
    }

    public async Task<ReportScheduleResponse> GetScheduleAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync(cancellationToken);
        await using var command = new SqlCommand("SELECT Frequency, LastSentAt FROM dbo.ReportSchedule WHERE Id = 1;", connection);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken)
            ? new ReportScheduleResponse { Frequency = reader.GetString(0), LastSentAt = reader.IsDBNull(1) ? null : reader.GetDateTime(1) }
            : new ReportScheduleResponse();
    }

    public async Task SetScheduleAsync(string frequency, CancellationToken cancellationToken = default)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync(cancellationToken);
        await using var command = new SqlCommand(
            @"IF EXISTS (SELECT 1 FROM dbo.ReportSchedule WITH (UPDLOCK, HOLDLOCK) WHERE Id = 1)
    UPDATE dbo.ReportSchedule SET Frequency = @Frequency WHERE Id = 1;
ELSE
    INSERT INTO dbo.ReportSchedule (Id, Frequency) VALUES (1, @Frequency);", connection);
        command.Parameters.Add(new SqlParameter("@Frequency", SqlDbType.NVarChar, 10) { Value = frequency });
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<bool> ClaimSendAsync(DateTime? previous, CancellationToken cancellationToken = default)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync(cancellationToken);
        await using var command = new SqlCommand(
            @"UPDATE dbo.ReportSchedule SET LastSentAt = SYSUTCDATETIME()
WHERE Id = 1 AND (LastSentAt = @Previous OR (LastSentAt IS NULL AND @Previous IS NULL));", connection);
        command.Parameters.Add(new SqlParameter("@Previous", SqlDbType.DateTime2) { Scale = 3, Value = (object?)previous ?? DBNull.Value });
        return await command.ExecuteNonQueryAsync(cancellationToken) > 0;
    }
}
