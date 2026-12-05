using ModelContextProtocol.Server;
using System.ComponentModel;
using System.Data;
using System.Text;
using System.Text.RegularExpressions;
using BCAS.McpServer.Database;

namespace BCAS.McpServer.Tools;

[McpServerToolType]
public class DatabaseTools
{
    [McpServerTool]
    [Description(
        "Executes a read-only SELECT query against the BCAS database. " +
        "Use this to retrieve records and information from existing tables.")]
    public static async Task<string> QueryDatabase(
        BcasDatabaseService database,
        [Description("A read-only SQL SELECT query.")]
        string sql)
    {
        if (string.IsNullOrWhiteSpace(sql))
            return "SQL query cannot be empty.";

        var trimmed = sql.Trim();

        if (!trimmed.StartsWith(
                "SELECT",
                StringComparison.OrdinalIgnoreCase))
        {
            return "Only SELECT queries are allowed.";
        }

        if (trimmed.Contains(';'))
        {
            return "Multiple SQL statements are not allowed.";
        }

        var blocked = BlockedOperation.Match(trimmed);

        if (blocked.Success)
        {
            return $"The SQL command contains a blocked operation: {blocked.Value.ToUpperInvariant()}";
        }

        try
        {
            var table = await database.QueryAsync(trimmed);

            return FormatTable(table);
        }
        catch (Exception ex)
        {
            return $"Database error: {ex.Message}";
        }
    }

    [McpServerTool]
    [Description(
        "Lists all user tables in the BCAS database. " +
        "Use this to discover available database tables.")]
    public static async Task<string> ListDatabaseTables(
        BcasDatabaseService database)
    {
        try
        {
            var table = await database.GetTablesAsync();

            if (table.Rows.Count == 0)
                return "No database tables were found.";

            var result = new StringBuilder();

            result.AppendLine("BCAS DATABASE TABLES");
            result.AppendLine("====================");

            foreach (DataRow row in table.Rows)
            {
                result.AppendLine(
                    $"{row["TABLE_SCHEMA"]}.{row["TABLE_NAME"]}");
            }

            result.AppendLine();
            result.AppendLine($"Total tables: {table.Rows.Count}");

            return result.ToString();
        }
        catch (Exception ex)
        {
            return $"Database error: {ex.Message}";
        }
    }

    [McpServerTool]
    [Description(
        "Shows the columns, data types, lengths, and nullability " +
        "of a specific BCAS database table.")]
    public static async Task<string> DescribeDatabaseTable(
        BcasDatabaseService database,
        [Description("The exact database table name.")]
        string tableName)
    {
        if (string.IsNullOrWhiteSpace(tableName))
            return "Table name cannot be empty.";

        try
        {
            var table = await database.GetTableColumnsAsync(tableName.Trim());

            if (table.Rows.Count == 0)
                return $"Table '{tableName}' was not found.";

            var result = new StringBuilder();

            result.AppendLine($"TABLE: {tableName}");
            result.AppendLine(
                "==================================================");

            foreach (DataRow row in table.Rows)
            {
                var columnName = row["COLUMN_NAME"]?.ToString();
                var dataType = row["DATA_TYPE"]?.ToString();
                var maxLength = row["CHARACTER_MAXIMUM_LENGTH"]?.ToString();
                var nullable = row["IS_NULLABLE"]?.ToString();

                result.AppendLine(
                    $"{columnName} | Type: {dataType} | " +
                    $"Max Length: {maxLength} | Nullable: {nullable}");
            }

            result.AppendLine();
            result.AppendLine($"Columns: {table.Rows.Count}");

            return result.ToString();
        }
        catch (Exception ex)
        {
            return $"Database error: {ex.Message}";
        }
    }

    [McpServerTool]
    [Description(
        "Shows foreign-key relationships involving a specific BCAS database table. " +
        "Use this to determine which tables are related to the specified table.")]
    public static async Task<string> GetTableRelationships(
        BcasDatabaseService database,
        [Description("The exact database table name.")]
        string tableName)
    {
        if (string.IsNullOrWhiteSpace(tableName))
            return "Table name cannot be empty.";

        try
        {
            var table = await database.GetTableRelationshipsAsync(tableName.Trim());

            if (table.Rows.Count == 0)
                return $"No foreign-key relationships were found for table '{tableName}'.";

            var result = new StringBuilder();

            result.AppendLine($"RELATIONSHIPS FOR: {tableName}");
            result.AppendLine(
                "==================================================");

            foreach (DataRow row in table.Rows)
            {
                result.AppendLine(
                    $"{row["ParentSchema"]}.{row["ParentTable"]}." +
                    $"{row["ParentColumn"]} " +
                    "→ " +
                    $"{row["ReferencedSchema"]}.{row["ReferencedTable"]}." +
                    $"{row["ReferencedColumn"]}");

                result.AppendLine(
                    $"Foreign Key: {row["ForeignKeyName"]}");

                result.AppendLine();
            }

            result.AppendLine($"Relationships: {table.Rows.Count}");

            return result.ToString();
        }
        catch (Exception ex)
        {
            return $"Database error: {ex.Message}";
        }
    }

    // Whole words anywhere in the query, whatever surrounds them (spaces, tabs, line breaks, brackets).
    // SELECT ... INTO creates a table, and OPENROWSET / OPENQUERY / xp_ and sp_ procedures reach outside the
    // query, so they are blocked with the writing keywords. The query also runs in a transaction that is
    // always rolled back, so this list is a second line of defence, not the only one.
    private static readonly Regex BlockedOperation = new(
        @"\b(INSERT|UPDATE|DELETE|DROP|ALTER|CREATE|TRUNCATE|EXEC|EXECUTE|MERGE|INTO|GRANT|REVOKE|DENY|BACKUP|RESTORE|DBCC|SHUTDOWN|WAITFOR|BULK|OPENROWSET|OPENQUERY|OPENDATASOURCE|XP_\w*|SP_\w*)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private static string FormatTable(DataTable table)
    {
        if (table.Rows.Count == 0)
            return "No records found.";

        var result = new StringBuilder();

        foreach (DataColumn column in table.Columns)
        {
            result.Append(column.ColumnName);
            result.Append(" | ");
        }

        result.AppendLine();

        foreach (DataRow row in table.Rows)
        {
            foreach (DataColumn column in table.Columns)
            {
                result.Append(
                    row[column] == DBNull.Value
                        ? "NULL"
                        : row[column]?.ToString());

                result.Append(" | ");
            }

            result.AppendLine();
        }

        result.AppendLine();
        result.AppendLine($"Records returned: {table.Rows.Count}");

        return result.ToString();
    }
}