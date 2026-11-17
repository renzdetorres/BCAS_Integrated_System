using System.Data;
using Microsoft.Data.SqlClient;

namespace BCAS.Api.Data;

/// <summary>One approved admission applicant, with the details the school's enrollment system (OASIS) asks for.</summary>
public class OasisExportRow
{
    public int ApplicationSeq { get; set; }
    public DateTime SubmittedAt { get; set; }
    public string LastName { get; set; } = string.Empty;
    public string FirstName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public DateTime? BirthDate { get; set; }
    public string? Sex { get; set; }
    public string? ContactNumber { get; set; }
    public string? Address { get; set; }
    public string? Department { get; set; }
    public string CourseAppliedFor { get; set; } = string.Empty;
    public string? YearLevel { get; set; }
    public string? AcademicTerm { get; set; }
    public string? AcademicYear { get; set; }
    public string ApplicationType { get; set; } = string.Empty;
    public string PreviousSchool { get; set; } = string.Empty;
    public string? GuardianName { get; set; }
    public string? GuardianPhone { get; set; }
}

public interface IOasisExportRepository
{
    /// <summary>Approved (ready for enrollment) admission applicants, for the academic year when one is given.</summary>
    Task<IReadOnlyList<OasisExportRow>> GetApprovedAsync(string? academicYear, CancellationToken cancellationToken = default);
}

public class OasisExportRepository : IOasisExportRepository
{
    private readonly IDbConnectionFactory _connectionFactory;

    public OasisExportRepository(IDbConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory;
    }

    public async Task<IReadOnlyList<OasisExportRow>> GetApprovedAsync(string? academicYear, CancellationToken cancellationToken = default)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync(cancellationToken);

        const string sql = @"
SELECT a.ApplicationSeq, a.SubmittedAt, u.LastName, u.FirstName, u.Email,
       p.BirthDate, a.Sex, p.ContactNumber,
       CONCAT_WS(N', ', NULLIF(p.AddressLine, N''), NULLIF(p.City, N''), NULLIF(p.Province, N''), NULLIF(p.PostalCode, N'')) AS Address,
       a.Department, a.CourseAppliedFor, a.YearLevel, a.AcademicTerm, a.AcademicYear, a.ApplicationType, a.PreviousSchool,
       a.GuardianName, a.GuardianPhone
FROM dbo.AdmissionApplications a
JOIN dbo.Users u ON u.UserId = a.UserId
LEFT JOIN dbo.ApplicantProfiles p ON p.UserId = a.UserId
WHERE a.Status = N'Approved' AND a.IsArchived = 0 AND (@AcademicYear IS NULL OR a.AcademicYear = @AcademicYear)
ORDER BY a.Department, a.CourseAppliedFor, u.LastName, u.FirstName;";

        await using var command = new SqlCommand(sql, connection);
        command.Parameters.Add(new SqlParameter("@AcademicYear", SqlDbType.NVarChar, 20) { Value = (object?)academicYear ?? DBNull.Value });
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);

        string? Text(string column) => reader.IsDBNull(reader.GetOrdinal(column)) ? null : reader.GetString(reader.GetOrdinal(column));

        var rows = new List<OasisExportRow>();
        while (await reader.ReadAsync(cancellationToken))
        {
            rows.Add(new OasisExportRow
            {
                ApplicationSeq = reader.GetInt32(reader.GetOrdinal("ApplicationSeq")),
                SubmittedAt = reader.GetDateTime(reader.GetOrdinal("SubmittedAt")),
                LastName = reader.GetString(reader.GetOrdinal("LastName")),
                FirstName = reader.GetString(reader.GetOrdinal("FirstName")),
                Email = reader.GetString(reader.GetOrdinal("Email")),
                BirthDate = reader.IsDBNull(reader.GetOrdinal("BirthDate")) ? null : reader.GetDateTime(reader.GetOrdinal("BirthDate")),
                Sex = Text("Sex"),
                ContactNumber = Text("ContactNumber"),
                Address = Text("Address"),
                Department = Text("Department"),
                CourseAppliedFor = reader.GetString(reader.GetOrdinal("CourseAppliedFor")),
                YearLevel = Text("YearLevel"),
                AcademicTerm = Text("AcademicTerm"),
                AcademicYear = Text("AcademicYear"),
                ApplicationType = reader.GetString(reader.GetOrdinal("ApplicationType")),
                PreviousSchool = reader.GetString(reader.GetOrdinal("PreviousSchool")),
                GuardianName = Text("GuardianName"),
                GuardianPhone = Text("GuardianPhone"),
            });
        }

        return rows;
    }
}
