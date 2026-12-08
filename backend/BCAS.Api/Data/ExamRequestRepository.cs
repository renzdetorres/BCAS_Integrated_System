using System.Data;
using BCAS.Api.Models;
using Microsoft.Data.SqlClient;

namespace BCAS.Api.Data;

/// <summary>Retake and appeal requests about released entrance exam results. One request per exam attempt.</summary>
public interface IExamRequestRepository
{
    /// <summary>Adds a Pending request. Returns false when that attempt already has one.</summary>
    Task<bool> InsertAsync(Guid applicationId, Guid userId, Guid resultId, string requestType, string reason, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ExamRequestResponse>> GetByUserIdAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>Every request, the undecided ones first.</summary>
    Task<IReadOnlyList<ExamRequestResponse>> GetAllAsync(CancellationToken cancellationToken = default);

    Task<ExamRequestResponse?> GetByIdAsync(Guid requestId, CancellationToken cancellationToken = default);

    /// <summary>Records the decision on a Pending request. Returns false when it was already decided.</summary>
    Task<bool> DecideAsync(Guid requestId, string status, string? note, Guid decidedByUserId, CancellationToken cancellationToken = default);
}

public class ExamRequestRepository : IExamRequestRepository
{
    private const string Select = @"
SELECT q.RequestId, q.ApplicationId, q.UserId, q.ResultId, q.RequestType, q.Reason, q.Status, q.DecisionNote, q.CreatedAt, q.DecidedAt,
       u.FirstName, u.LastName, u.Email, a.CourseAppliedFor, a.Department, r.Attempt, r.Result, r.Score
FROM dbo.ExamRequests q
JOIN dbo.Users u ON u.UserId = q.UserId
JOIN dbo.AdmissionApplications a ON a.ApplicationId = q.ApplicationId
JOIN dbo.ExamResults r ON r.ResultId = q.ResultId";

    private readonly IDbConnectionFactory _connectionFactory;

    public ExamRequestRepository(IDbConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory;
    }

    public async Task<bool> InsertAsync(Guid applicationId, Guid userId, Guid resultId, string requestType, string reason, CancellationToken cancellationToken = default)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync(cancellationToken);

        const string sql = @"
INSERT INTO dbo.ExamRequests (ApplicationId, UserId, ResultId, RequestType, Reason)
SELECT @ApplicationId, @UserId, @ResultId, @RequestType, @Reason
WHERE NOT EXISTS (SELECT 1 FROM dbo.ExamRequests WITH (UPDLOCK, HOLDLOCK) WHERE ResultId = @ResultId);";

        await using var command = new SqlCommand(sql, connection);
        command.Parameters.Add(new SqlParameter("@ApplicationId", SqlDbType.UniqueIdentifier) { Value = applicationId });
        command.Parameters.Add(new SqlParameter("@UserId", SqlDbType.UniqueIdentifier) { Value = userId });
        command.Parameters.Add(new SqlParameter("@ResultId", SqlDbType.UniqueIdentifier) { Value = resultId });
        command.Parameters.Add(new SqlParameter("@RequestType", SqlDbType.NVarChar, 10) { Value = requestType });
        command.Parameters.Add(new SqlParameter("@Reason", SqlDbType.NVarChar, 1000) { Value = reason });
        return await command.ExecuteNonQueryAsync(cancellationToken) > 0;
    }

    public Task<IReadOnlyList<ExamRequestResponse>> GetByUserIdAsync(Guid userId, CancellationToken cancellationToken = default) =>
        QueryAsync(" WHERE q.UserId = @Id ORDER BY q.CreatedAt DESC;", userId, cancellationToken);

    public Task<IReadOnlyList<ExamRequestResponse>> GetAllAsync(CancellationToken cancellationToken = default) =>
        QueryAsync(" ORDER BY CASE WHEN q.Status = N'Pending' THEN 0 ELSE 1 END, q.CreatedAt DESC;", null, cancellationToken);

    public async Task<ExamRequestResponse?> GetByIdAsync(Guid requestId, CancellationToken cancellationToken = default) =>
        (await QueryAsync(" WHERE q.RequestId = @Id;", requestId, cancellationToken)).FirstOrDefault();

    public async Task<bool> DecideAsync(Guid requestId, string status, string? note, Guid decidedByUserId, CancellationToken cancellationToken = default)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync(cancellationToken);

        await using var command = new SqlCommand(@"
UPDATE dbo.ExamRequests
SET Status = @Status, DecisionNote = @Note, DecidedByUserId = @By, DecidedAt = SYSUTCDATETIME()
WHERE RequestId = @RequestId AND Status = N'Pending';", connection);
        command.Parameters.Add(new SqlParameter("@RequestId", SqlDbType.UniqueIdentifier) { Value = requestId });
        command.Parameters.Add(new SqlParameter("@Status", SqlDbType.NVarChar, 10) { Value = status });
        command.Parameters.Add(new SqlParameter("@Note", SqlDbType.NVarChar, 500) { Value = (object?)note ?? DBNull.Value });
        command.Parameters.Add(new SqlParameter("@By", SqlDbType.UniqueIdentifier) { Value = decidedByUserId });
        return await command.ExecuteNonQueryAsync(cancellationToken) > 0;
    }

    private async Task<IReadOnlyList<ExamRequestResponse>> QueryAsync(string tail, Guid? id, CancellationToken cancellationToken)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync(cancellationToken);

        await using var command = new SqlCommand(Select + tail, connection);
        if (id is not null)
        {
            command.Parameters.Add(new SqlParameter("@Id", SqlDbType.UniqueIdentifier) { Value = id.Value });
        }

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var rows = new List<ExamRequestResponse>();
        while (await reader.ReadAsync(cancellationToken))
        {
            rows.Add(new ExamRequestResponse
            {
                RequestId = reader.GetGuid(0),
                ApplicationId = reader.GetGuid(1),
                UserId = reader.GetGuid(2),
                ResultId = reader.GetGuid(3),
                RequestType = reader.GetString(4),
                Reason = reader.GetString(5),
                Status = reader.GetString(6),
                DecisionNote = reader.IsDBNull(7) ? null : reader.GetString(7),
                CreatedAt = reader.GetDateTime(8),
                DecidedAt = reader.IsDBNull(9) ? null : reader.GetDateTime(9),
                ApplicantName = $"{reader.GetString(10)} {reader.GetString(11)}",
                ApplicantEmail = reader.GetString(12),
                CourseAppliedFor = reader.GetString(13),
                Department = reader.IsDBNull(14) ? null : reader.GetString(14),
                Attempt = reader.GetInt32(15),
                Result = reader.GetString(16),
                Score = reader.IsDBNull(17) ? null : reader.GetDecimal(17),
            });
        }

        return rows;
    }
}
