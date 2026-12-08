using System.Data;
using BCAS.Api.Constants;
using BCAS.Api.Models;
using Microsoft.Data.SqlClient;

namespace BCAS.Api.Data;

/// <summary>
/// The scholarship exam's results, shown on the same staff Exam Results list as the entrance exam's. Like the entrance
/// exam, a score is recorded first (ReleasedAt is null) and released to the applicant afterwards.
/// </summary>
public interface IScholarshipExamResultRepository
{
    /// <summary>Scholarship applicants who sat the exam and are waiting for a result, and those who already have one.</summary>
    Task<IReadOnlyList<ExamResultQueueItem>> GetQueueAsync(CancellationToken cancellationToken = default);

    Task<ExamResultQueueItem?> GetQueueItemAsync(Guid applicationId, CancellationToken cancellationToken = default);

    /// <summary>Records the first result for an application. There is one result per scholarship application.</summary>
    Task InsertAsync(Guid applicationId, string result, decimal? score, string? remarks, Guid recordedByUserId, CancellationToken cancellationToken = default);

    /// <summary>Corrects a result that has not been released. Returns false when there is none to correct.</summary>
    Task<bool> UpdatePendingAsync(Guid applicationId, string result, decimal? score, string? remarks, Guid recordedByUserId, CancellationToken cancellationToken = default);

    /// <summary>Marks the recorded result as released to the applicant. Returns false when there was none.</summary>
    Task<bool> ReleaseAsync(Guid applicationId, CancellationToken cancellationToken = default);

    /// <summary>Corrects the score and result after release. Returns false when there is none.</summary>
    Task<bool> CorrectReleasedAsync(Guid applicationId, string result, decimal? score, Guid correctedByUserId, CancellationToken cancellationToken = default);
}

public class ScholarshipExamResultRepository : IScholarshipExamResultRepository
{
    // An applicant whose exam is marked done and whose result is not released yet reads as "ExamDone", the same status
    // an entrance applicant has at that point, so the staff list treats both exams alike.
    private const string QueueSelect = @"
SELECT sa.ApplicationId, sa.UserId, u.FirstName, u.LastName, u.Email, ad.Department,
       sc.Name AS ScholarshipName, sa.LevelApplied,
       CASE WHEN sa.Status = N'Evaluation' AND sel.ExamStatus = N'ExamDone' AND er.ReleasedAt IS NULL THEN N'ExamDone' ELSE sa.Status END AS Status,
       sch.ExamDate,
       er.Result, er.Score, er.Remarks, er.RecordedAt, er.ReleasedAt,
       CASE WHEN er.ReleasedAt IS NULL THEN 0 ELSE 1 END AS Attempts
FROM dbo.ScholarshipApplications sa
JOIN dbo.Users u ON u.UserId = sa.UserId
JOIN dbo.Scholarships sc ON sc.ScholarshipId = sa.ScholarshipId
JOIN dbo.ExamScheduleSelections sel ON sel.UserId = sa.UserId AND sel.ExamType = N'Scholarship Exam'
LEFT JOIN dbo.ExamSchedules sch ON sch.ExamScheduleId = sel.ExamScheduleId
LEFT JOIN dbo.vw_ApplicantDepartments ad ON ad.UserId = sa.UserId
LEFT JOIN dbo.ScholarshipExamResults er ON er.ApplicationId = sa.ApplicationId";

    private readonly IDbConnectionFactory _connectionFactory;

    public ScholarshipExamResultRepository(IDbConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory;
    }

    public async Task<IReadOnlyList<ExamResultQueueItem>> GetQueueAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync(cancellationToken);

        await using var command = new SqlCommand(QueueSelect + @"
WHERE (sa.Status = N'Evaluation' AND sel.ExamStatus = N'ExamDone') OR er.ApplicationId IS NOT NULL
ORDER BY CASE WHEN er.ApplicationId IS NULL THEN 0 ELSE 1 END, ISNULL(er.RecordedAt, sa.SubmittedAt) DESC;", connection);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);

        var items = new List<ExamResultQueueItem>();
        while (await reader.ReadAsync(cancellationToken))
        {
            items.Add(MapQueueItem(reader));
        }

        return items;
    }

    public async Task<ExamResultQueueItem?> GetQueueItemAsync(Guid applicationId, CancellationToken cancellationToken = default)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync(cancellationToken);

        await using var command = new SqlCommand(QueueSelect + " WHERE sa.ApplicationId = @ApplicationId;", connection);
        command.Parameters.Add(new SqlParameter("@ApplicationId", SqlDbType.UniqueIdentifier) { Value = applicationId });
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? MapQueueItem(reader) : null;
    }

    public async Task InsertAsync(Guid applicationId, string result, decimal? score, string? remarks, Guid recordedByUserId, CancellationToken cancellationToken = default)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync(cancellationToken);

        await using var command = new SqlCommand(
            "INSERT INTO dbo.ScholarshipExamResults (ApplicationId, Result, Score, Remarks, RecordedByUserId) VALUES (@ApplicationId, @Result, @Score, @Remarks, @By);",
            connection);
        AddParameters(command, applicationId, result, score, remarks, recordedByUserId);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<bool> UpdatePendingAsync(Guid applicationId, string result, decimal? score, string? remarks, Guid recordedByUserId, CancellationToken cancellationToken = default)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync(cancellationToken);

        await using var command = new SqlCommand(@"
UPDATE dbo.ScholarshipExamResults
SET Result = @Result, Score = @Score, Remarks = @Remarks, RecordedByUserId = @By, RecordedAt = SYSUTCDATETIME()
WHERE ApplicationId = @ApplicationId AND ReleasedAt IS NULL;", connection);
        AddParameters(command, applicationId, result, score, remarks, recordedByUserId);
        return await command.ExecuteNonQueryAsync(cancellationToken) > 0;
    }

    public async Task<bool> ReleaseAsync(Guid applicationId, CancellationToken cancellationToken = default)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync(cancellationToken);

        await using var command = new SqlCommand(
            "UPDATE dbo.ScholarshipExamResults SET ReleasedAt = SYSUTCDATETIME() WHERE ApplicationId = @ApplicationId AND ReleasedAt IS NULL;", connection);
        command.Parameters.Add(new SqlParameter("@ApplicationId", SqlDbType.UniqueIdentifier) { Value = applicationId });
        return await command.ExecuteNonQueryAsync(cancellationToken) > 0;
    }

    public async Task<bool> CorrectReleasedAsync(Guid applicationId, string result, decimal? score, Guid correctedByUserId, CancellationToken cancellationToken = default)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync(cancellationToken);

        await using var command = new SqlCommand(@"
UPDATE dbo.ScholarshipExamResults
SET Result = @Result, Score = @Score, RecordedByUserId = @By
WHERE ApplicationId = @ApplicationId AND ReleasedAt IS NOT NULL;", connection);
        AddParameters(command, applicationId, result, score, null, correctedByUserId);
        return await command.ExecuteNonQueryAsync(cancellationToken) > 0;
    }

    private static void AddParameters(SqlCommand command, Guid applicationId, string result, decimal? score, string? remarks, Guid recordedByUserId)
    {
        command.Parameters.Add(new SqlParameter("@ApplicationId", SqlDbType.UniqueIdentifier) { Value = applicationId });
        command.Parameters.Add(new SqlParameter("@Result", SqlDbType.NVarChar, 10) { Value = result });
        command.Parameters.Add(new SqlParameter("@Score", SqlDbType.Decimal) { Precision = 5, Scale = 2, Value = (object?)score ?? DBNull.Value });
        command.Parameters.Add(new SqlParameter("@Remarks", SqlDbType.NVarChar, 500) { Value = (object?)remarks ?? DBNull.Value });
        command.Parameters.Add(new SqlParameter("@By", SqlDbType.UniqueIdentifier) { Value = recordedByUserId });
    }

    private static ExamResultQueueItem MapQueueItem(SqlDataReader reader)
    {
        string? Text(string column) => reader.IsDBNull(reader.GetOrdinal(column)) ? null : reader.GetString(reader.GetOrdinal(column));

        return new ExamResultQueueItem
        {
            ExamType = ExamTypes.Scholarship,
            ApplicationId = reader.GetGuid(reader.GetOrdinal("ApplicationId")),
            UserId = reader.GetGuid(reader.GetOrdinal("UserId")),
            ApplicantName = $"{reader.GetString(reader.GetOrdinal("FirstName"))} {reader.GetString(reader.GetOrdinal("LastName"))}",
            ApplicantEmail = reader.GetString(reader.GetOrdinal("Email")),
            Department = Text("Department"),
            // The list's "Applied for" column: the scholarship they sat the exam for.
            CourseAppliedFor = reader.GetString(reader.GetOrdinal("ScholarshipName")),
            YearLevel = Text("LevelApplied"),
            ApplicationStatus = reader.GetString(reader.GetOrdinal("Status")),
            ExamDate = reader.IsDBNull(reader.GetOrdinal("ExamDate")) ? null : DateOnly.FromDateTime(reader.GetDateTime(reader.GetOrdinal("ExamDate"))),
            Result = Text("Result"),
            Score = reader.IsDBNull(reader.GetOrdinal("Score")) ? null : reader.GetDecimal(reader.GetOrdinal("Score")),
            Remarks = Text("Remarks"),
            Attempts = reader.GetInt32(reader.GetOrdinal("Attempts")),
            RecordedAt = reader.IsDBNull(reader.GetOrdinal("RecordedAt")) ? null : reader.GetDateTime(reader.GetOrdinal("RecordedAt")),
            ReleasedAt = reader.IsDBNull(reader.GetOrdinal("ReleasedAt")) ? null : reader.GetDateTime(reader.GetOrdinal("ReleasedAt")),
        };
    }
}
