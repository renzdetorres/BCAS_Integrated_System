using System.Data;
using BCAS.Api.Models;
using Microsoft.Data.SqlClient;

namespace BCAS.Api.Data;

/// <summary>
/// The score history of both exams: every time a score is recorded, corrected, released or corrected after release,
/// one row says who did it, what changed and why. The rows are only ever added, never edited.
/// </summary>
public interface IExamScoreChangeRepository
{
    Task AddAsync(
        Guid applicationId,
        string examType,
        string action,
        decimal? oldScore,
        decimal? newScore,
        string? oldResult,
        string? newResult,
        string? reason,
        Guid changedByUserId,
        CancellationToken cancellationToken = default);

    /// <summary>The history of one application's exam, newest first.</summary>
    Task<IReadOnlyList<ExamScoreChangeResponse>> GetAsync(Guid applicationId, string examType, CancellationToken cancellationToken = default);
}

public class ExamScoreChangeRepository : IExamScoreChangeRepository
{
    private readonly IDbConnectionFactory _connectionFactory;

    public ExamScoreChangeRepository(IDbConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory;
    }

    public async Task AddAsync(
        Guid applicationId, string examType, string action, decimal? oldScore, decimal? newScore,
        string? oldResult, string? newResult, string? reason, Guid changedByUserId, CancellationToken cancellationToken = default)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync(cancellationToken);

        const string sql = @"
INSERT INTO dbo.ExamScoreChanges (ApplicationId, ExamType, Action, OldScore, NewScore, OldResult, NewResult, Reason, ChangedByUserId)
VALUES (@ApplicationId, @ExamType, @Action, @OldScore, @NewScore, @OldResult, @NewResult, @Reason, @ChangedByUserId);";

        await using var command = new SqlCommand(sql, connection);
        command.Parameters.Add(new SqlParameter("@ApplicationId", SqlDbType.UniqueIdentifier) { Value = applicationId });
        command.Parameters.Add(new SqlParameter("@ExamType", SqlDbType.NVarChar, 20) { Value = examType });
        command.Parameters.Add(new SqlParameter("@Action", SqlDbType.NVarChar, 30) { Value = action });
        command.Parameters.Add(new SqlParameter("@OldScore", SqlDbType.Decimal) { Precision = 5, Scale = 2, Value = (object?)oldScore ?? DBNull.Value });
        command.Parameters.Add(new SqlParameter("@NewScore", SqlDbType.Decimal) { Precision = 5, Scale = 2, Value = (object?)newScore ?? DBNull.Value });
        command.Parameters.Add(new SqlParameter("@OldResult", SqlDbType.NVarChar, 10) { Value = (object?)oldResult ?? DBNull.Value });
        command.Parameters.Add(new SqlParameter("@NewResult", SqlDbType.NVarChar, 10) { Value = (object?)newResult ?? DBNull.Value });
        command.Parameters.Add(new SqlParameter("@Reason", SqlDbType.NVarChar, 500) { Value = (object?)reason ?? DBNull.Value });
        command.Parameters.Add(new SqlParameter("@ChangedByUserId", SqlDbType.UniqueIdentifier) { Value = changedByUserId });
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<ExamScoreChangeResponse>> GetAsync(Guid applicationId, string examType, CancellationToken cancellationToken = default)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync(cancellationToken);

        const string sql = @"
SELECT c.ChangedAt, c.Action, u.FirstName, u.LastName, c.OldScore, c.NewScore, c.OldResult, c.NewResult, c.Reason
FROM dbo.ExamScoreChanges c
JOIN dbo.Users u ON u.UserId = c.ChangedByUserId
WHERE c.ApplicationId = @ApplicationId AND c.ExamType = @ExamType
ORDER BY c.ChangedAt DESC;";

        await using var command = new SqlCommand(sql, connection);
        command.Parameters.Add(new SqlParameter("@ApplicationId", SqlDbType.UniqueIdentifier) { Value = applicationId });
        command.Parameters.Add(new SqlParameter("@ExamType", SqlDbType.NVarChar, 20) { Value = examType });
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);

        var rows = new List<ExamScoreChangeResponse>();
        while (await reader.ReadAsync(cancellationToken))
        {
            rows.Add(new ExamScoreChangeResponse
            {
                ChangedAt = reader.GetDateTime(0),
                Action = reader.GetString(1),
                ChangedBy = $"{reader.GetString(2)} {reader.GetString(3)}",
                OldScore = reader.IsDBNull(4) ? null : reader.GetDecimal(4),
                NewScore = reader.IsDBNull(5) ? null : reader.GetDecimal(5),
                OldResult = reader.IsDBNull(6) ? null : reader.GetString(6),
                NewResult = reader.IsDBNull(7) ? null : reader.GetString(7),
                Reason = reader.IsDBNull(8) ? null : reader.GetString(8),
            });
        }

        return rows;
    }
}
