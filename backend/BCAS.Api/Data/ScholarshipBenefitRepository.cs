using System.Data;
using BCAS.Api.Models;
using Microsoft.Data.SqlClient;

namespace BCAS.Api.Data;

/// <summary>The scholarship benefit table: every scholarship type of every level, in one table.</summary>
public interface IScholarshipBenefitRepository
{
    /// <summary>All types, grouped by level, the best one (highest average) first.</summary>
    Task<IReadOnlyList<ScholarshipBenefitTier>> GetAllAsync(CancellationToken cancellationToken = default);

    /// <summary>Adds (tierId null) or changes a type. Returns false when the level already has that name, or the row is gone.</summary>
    Task<bool> SaveAsync(int? tierId, SaveScholarshipBenefitTierRequest tier, CancellationToken cancellationToken = default);

    Task<bool> DeleteAsync(int tierId, CancellationToken cancellationToken = default);
}

public class ScholarshipBenefitRepository : IScholarshipBenefitRepository
{
    private readonly IDbConnectionFactory _connectionFactory;

    public ScholarshipBenefitRepository(IDbConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory;
    }

    public async Task<IReadOnlyList<ScholarshipBenefitTier>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync(cancellationToken);

        const string sql = @"
SELECT TierId, Level, Name, Benefit, TuitionPercent, MinAverage, GradePoint, LowestGradeAllowed, Conditions
FROM dbo.ScholarshipBenefitTiers
ORDER BY CASE Level WHEN N'Grade 7' THEN 1 WHEN N'Grade 11' THEN 2 ELSE 3 END, MinAverage DESC, Name;";

        await using var command = new SqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);

        var tiers = new List<ScholarshipBenefitTier>();
        while (await reader.ReadAsync(cancellationToken))
        {
            tiers.Add(new ScholarshipBenefitTier
            {
                TierId = reader.GetInt32(0),
                Level = reader.GetString(1),
                Name = reader.GetString(2),
                Benefit = reader.GetString(3),
                TuitionPercent = reader.GetInt32(4),
                MinAverage = reader.GetDecimal(5),
                GradePoint = reader.IsDBNull(6) ? null : reader.GetDecimal(6),
                LowestGradeAllowed = reader.IsDBNull(7) ? null : reader.GetDecimal(7),
                Conditions = reader.IsDBNull(8) ? null : reader.GetString(8),
            });
        }

        return tiers;
    }

    public async Task<bool> SaveAsync(int? tierId, SaveScholarshipBenefitTierRequest tier, CancellationToken cancellationToken = default)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync(cancellationToken);

        const string insert = @"
INSERT INTO dbo.ScholarshipBenefitTiers (Level, Name, Benefit, TuitionPercent, MinAverage, GradePoint, LowestGradeAllowed, Conditions)
VALUES (@Level, @Name, @Benefit, @TuitionPercent, @MinAverage, @GradePoint, @LowestGradeAllowed, @Conditions);";
        const string update = @"
UPDATE dbo.ScholarshipBenefitTiers
SET Level = @Level, Name = @Name, Benefit = @Benefit, TuitionPercent = @TuitionPercent, MinAverage = @MinAverage,
    GradePoint = @GradePoint, LowestGradeAllowed = @LowestGradeAllowed, Conditions = @Conditions
WHERE TierId = @TierId;";

        await using var command = new SqlCommand(tierId is null ? insert : update, connection);
        var college = tier.Level == "First Year College";
        if (tierId is not null)
        {
            command.Parameters.Add(new SqlParameter("@TierId", SqlDbType.Int) { Value = tierId.Value });
        }

        command.Parameters.Add(new SqlParameter("@Level", SqlDbType.NVarChar, 30) { Value = tier.Level });
        command.Parameters.Add(new SqlParameter("@Name", SqlDbType.NVarChar, 100) { Value = tier.Name!.Trim() });
        command.Parameters.Add(new SqlParameter("@Benefit", SqlDbType.NVarChar, 300) { Value = tier.Benefit!.Trim() });
        command.Parameters.Add(new SqlParameter("@TuitionPercent", SqlDbType.Int) { Value = tier.TuitionPercent!.Value });
        command.Parameters.Add(new SqlParameter("@MinAverage", SqlDbType.Decimal) { Precision = 5, Scale = 2, Value = tier.MinAverage!.Value });
        // The 1.00-scale columns only mean something for College.
        command.Parameters.Add(new SqlParameter("@GradePoint", SqlDbType.Decimal) { Precision = 3, Scale = 2, Value = college ? (object?)tier.GradePoint ?? DBNull.Value : DBNull.Value });
        command.Parameters.Add(new SqlParameter("@LowestGradeAllowed", SqlDbType.Decimal) { Precision = 3, Scale = 2, Value = college ? (object?)tier.LowestGradeAllowed ?? DBNull.Value : DBNull.Value });
        command.Parameters.Add(new SqlParameter("@Conditions", SqlDbType.NVarChar, 500) { Value = string.IsNullOrWhiteSpace(tier.Conditions) ? DBNull.Value : tier.Conditions.Trim() });

        try
        {
            return await command.ExecuteNonQueryAsync(cancellationToken) > 0;
        }
        catch (SqlException ex) when (ex.Number is 2601 or 2627)
        {
            return false;
        }
    }

    public async Task<bool> DeleteAsync(int tierId, CancellationToken cancellationToken = default)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync(cancellationToken);

        await using var command = new SqlCommand("DELETE FROM dbo.ScholarshipBenefitTiers WHERE TierId = @TierId;", connection);
        command.Parameters.Add(new SqlParameter("@TierId", SqlDbType.Int) { Value = tierId });
        return await command.ExecuteNonQueryAsync(cancellationToken) > 0;
    }
}
