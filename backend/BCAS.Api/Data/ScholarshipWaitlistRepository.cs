using System.Data;
using BCAS.Api.Models;
using Microsoft.Data.SqlClient;

namespace BCAS.Api.Data;

/// <summary>The scholarship waiting line and the optional number of scholarship slots per level.</summary>
public interface IScholarshipWaitlistRepository
{
    /// <summary>Waitlisted applications, whoever has waited longest first.</summary>
    Task<IReadOnlyList<Guid>> GetQueueAsync(CancellationToken cancellationToken = default);

    /// <summary>How many applicants wait for each scholarship.</summary>
    Task<IReadOnlyDictionary<int, int>> CountByScholarshipAsync(CancellationToken cancellationToken = default);

    /// <summary>Every level with its limit (null = no limit), the places taken and the number waiting.</summary>
    Task<IReadOnlyList<ScholarshipLevelSlots>> GetLevelsAsync(CancellationToken cancellationToken = default);

    /// <summary>Sets a level's limit, or removes it when null.</summary>
    Task SetLevelLimitAsync(string level, int? totalSlots, CancellationToken cancellationToken = default);
}

public class ScholarshipWaitlistRepository : IScholarshipWaitlistRepository
{
    private readonly IDbConnectionFactory _connectionFactory;

    public ScholarshipWaitlistRepository(IDbConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory;
    }

    public async Task<IReadOnlyList<Guid>> GetQueueAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync(cancellationToken);
        await using var command = new SqlCommand(
            "SELECT ApplicationId FROM dbo.ScholarshipApplications WHERE Status = N'Waitlisted' AND IsArchived = 0 ORDER BY SubmittedAt;", connection);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);

        var ids = new List<Guid>();
        while (await reader.ReadAsync(cancellationToken))
        {
            ids.Add(reader.GetGuid(0));
        }

        return ids;
    }

    public async Task<IReadOnlyDictionary<int, int>> CountByScholarshipAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync(cancellationToken);
        await using var command = new SqlCommand(
            "SELECT ScholarshipId, COUNT(*) FROM dbo.ScholarshipApplications WHERE Status = N'Waitlisted' AND IsArchived = 0 GROUP BY ScholarshipId;",
            connection);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);

        var counts = new Dictionary<int, int>();
        while (await reader.ReadAsync(cancellationToken))
        {
            counts[reader.GetInt32(0)] = reader.GetInt32(1);
        }

        return counts;
    }

    public async Task<IReadOnlyList<ScholarshipLevelSlots>> GetLevelsAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync(cancellationToken);

        const string sql = @"
SELECT v.Level, l.TotalSlots,
       (SELECT COUNT(*) FROM dbo.ScholarshipApplications a
        WHERE a.LevelApplied = v.Level AND a.Status NOT IN (N'Waitlisted', N'Rejected') AND a.IsArchived = 0) AS Taken,
       (SELECT COUNT(*) FROM dbo.ScholarshipApplications a
        WHERE a.LevelApplied = v.Level AND a.Status = N'Waitlisted' AND a.IsArchived = 0) AS Waiting,
       (SELECT COUNT(*) FROM dbo.ScholarshipApplications a
        WHERE a.LevelApplied = v.Level AND a.IsArchived = 0) AS Applicants
FROM (VALUES (1, N'Grade 7'), (2, N'Grade 11'), (3, N'First Year College')) AS v(SortOrder, Level)
LEFT JOIN dbo.ScholarshipLevelSlots l ON l.Level = v.Level
ORDER BY v.SortOrder;";

        await using var command = new SqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);

        var levels = new List<ScholarshipLevelSlots>();
        while (await reader.ReadAsync(cancellationToken))
        {
            levels.Add(new ScholarshipLevelSlots
            {
                Level = reader.GetString(0),
                TotalSlots = reader.IsDBNull(1) ? null : reader.GetInt32(1),
                Taken = reader.GetInt32(2),
                Waiting = reader.GetInt32(3),
                Applicants = reader.GetInt32(4),
            });
        }

        return levels;
    }

    public async Task SetLevelLimitAsync(string level, int? totalSlots, CancellationToken cancellationToken = default)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync(cancellationToken);

        const string sql = @"
IF @TotalSlots IS NULL
    DELETE FROM dbo.ScholarshipLevelSlots WHERE Level = @Level;
ELSE IF EXISTS (SELECT 1 FROM dbo.ScholarshipLevelSlots WITH (UPDLOCK, HOLDLOCK) WHERE Level = @Level)
    UPDATE dbo.ScholarshipLevelSlots SET TotalSlots = @TotalSlots WHERE Level = @Level;
ELSE
    INSERT INTO dbo.ScholarshipLevelSlots (Level, TotalSlots) VALUES (@Level, @TotalSlots);";

        await using var command = new SqlCommand(sql, connection);
        command.Parameters.Add(new SqlParameter("@Level", SqlDbType.NVarChar, 30) { Value = level });
        command.Parameters.Add(new SqlParameter("@TotalSlots", SqlDbType.Int) { Value = (object?)totalSlots ?? DBNull.Value });
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
