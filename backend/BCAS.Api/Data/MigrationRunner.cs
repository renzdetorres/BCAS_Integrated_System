using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;

namespace BCAS.Api.Data;

/// <summary>
/// Applies the numbered SQL files in Data/Migrations, each exactly once and in order, and records them in
/// dbo.SchemaMigrations. To change the database from now on, add a new file (0002_what_it_does.sql); never edit one
/// that has already been released.
/// </summary>
public static partial class MigrationRunner
{
    [GeneratedRegex(@"^\s*GO\s*$", RegexOptions.IgnoreCase | RegexOptions.Multiline)]
    private static partial Regex BatchSeparator();

    /// <summary>The embedded migrations as (file name, SQL), in the order they run.</summary>
    public static IReadOnlyList<(string Name, string Sql)> Load()
    {
        var assembly = Assembly.GetExecutingAssembly();
        const string marker = ".Data.Migrations.";
        return assembly.GetManifestResourceNames()
            .Where(resource => resource.Contains(marker, StringComparison.Ordinal) && resource.EndsWith(".sql", StringComparison.OrdinalIgnoreCase))
            .Select(resource =>
            {
                using var reader = new StreamReader(assembly.GetManifestResourceStream(resource)!);
                return (resource[(resource.IndexOf(marker, StringComparison.Ordinal) + marker.Length)..], reader.ReadToEnd());
            })
            .OrderBy(m => m.Item1, StringComparer.Ordinal)
            .ToList();
    }

    public static IReadOnlyList<string> Batches(string sql) =>
        BatchSeparator().Split(sql).Where(batch => !string.IsNullOrWhiteSpace(batch)).ToList();

    /// <summary>Runs whatever has not run yet. A failing file is rolled back, logged, and stops the ones after it.</summary>
    public static async Task ApplyAsync(SqlConnection connection, ILogger logger)
    {
        await using (var create = new SqlCommand(
            @"IF OBJECT_ID(N'dbo.SchemaMigrations', N'U') IS NULL
    CREATE TABLE dbo.SchemaMigrations
    (
        Name      NVARCHAR(200) NOT NULL CONSTRAINT PK_SchemaMigrations PRIMARY KEY,
        AppliedAt DATETIME2(3)  NOT NULL CONSTRAINT DF_SchemaMigrations_AppliedAt DEFAULT SYSUTCDATETIME()
    );", connection))
        {
            await create.ExecuteNonQueryAsync();
        }

        var applied = new HashSet<string>(StringComparer.Ordinal);
        await using (var read = new SqlCommand("SELECT Name FROM dbo.SchemaMigrations;", connection))
        await using (var reader = await read.ExecuteReaderAsync())
        {
            while (await reader.ReadAsync()) applied.Add(reader.GetString(0));
        }

        foreach (var (name, sql) in Load().Where(m => !applied.Contains(m.Name)))
        {
            await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync();
            try
            {
                foreach (var batch in Batches(sql))
                {
                    await using var command = new SqlCommand(batch, connection, transaction);
                    await command.ExecuteNonQueryAsync();
                }

                await using (var record = new SqlCommand("INSERT INTO dbo.SchemaMigrations (Name) VALUES (@Name);", connection, transaction))
                {
                    record.Parameters.AddWithValue("@Name", name);
                    await record.ExecuteNonQueryAsync();
                }

                await transaction.CommitAsync();
                logger.LogInformation("Database migration {Name} applied.", name);
            }
            catch (SqlException ex)
            {
                await transaction.RollbackAsync();
                logger.LogError("Database migration {Name} failed and was rolled back: {Message}", name, ex.Message);
                return;
            }
        }
    }
}
