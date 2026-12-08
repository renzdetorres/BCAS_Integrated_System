using System.Data;
using BCAS.Api.Models;
using Microsoft.Data.SqlClient;

namespace BCAS.Api.Data;

public interface IHighlightsRepository
{
    Task<IReadOnlyList<DashboardHighlight>> GetAsync(string role, Guid userId, CancellationToken cancellationToken = default);
}

public class HighlightsRepository : IHighlightsRepository
{
    /// <summary>One figure: its label, the page it leads to and the count query (which may use @UserId).</summary>
    public sealed record Figure(string Label, string Link, string CountSql);

    private const string AwaitingScore =
        "SELECT COUNT(*) FROM dbo.AdmissionApplications a WHERE a.IsArchived = 0 AND a.Status = N'ExamDone' AND NOT EXISTS (SELECT 1 FROM dbo.ExamResults r WHERE r.ApplicationId = a.ApplicationId AND r.ReleasedAt IS NULL)";
    private const string HeldScores = "SELECT COUNT(*) FROM dbo.ExamResults WHERE ReleasedAt IS NULL";
    private const string ScholarshipApplicants = "SELECT COUNT(*) FROM dbo.ScholarshipApplications WHERE IsArchived = 0";
    private const string Waitlisted = "SELECT COUNT(*) FROM dbo.ScholarshipApplications WHERE IsArchived = 0 AND Status = N'Waitlisted'";
    private const string ToScreen =
        "SELECT COUNT(*) FROM dbo.ScholarshipApplications WHERE IsArchived = 0 AND Status IN (N'Submitted', N'DocumentsVerified', N'EligibilityScreening')";

    // An Academic Head only counts their own department.
    private const string InMyDepartment = "(SELECT Department FROM dbo.Users WHERE UserId = @UserId)";

    public static IReadOnlyList<Figure> For(string role) => role switch
    {
        "Admin" => new[]
        {
            new Figure("Retake and appeal requests waiting", "/admin/exam-requests", "SELECT COUNT(*) FROM dbo.ExamRequests WHERE Status = N'Pending'"),
            new Figure("Exam scores to encode", "/admin/exam-results", AwaitingScore),
            new Figure("Scholarship applicants", "/admin/scholarship-slots", ScholarshipApplicants),
            new Figure("On the scholarship waitlist", "/admin/scholarship-slots", Waitlisted),
        },
        "Evaluator" => new[]
        {
            new Figure("Scholarship applications to screen", "/evaluator/scholarship-screening", ToScreen),
            new Figure("Scholarship applicants", "/evaluator/scholarship-slots", ScholarshipApplicants),
            new Figure("On the scholarship waitlist", "/evaluator/scholarship-slots", Waitlisted),
        },
        "SupportStaff" => new[]
        {
            new Figure("Exam scores to encode", "/support-staff/exam-results", AwaitingScore),
            new Figure("Scores held for release", "/support-staff/exam-results", HeldScores),
            new Figure("Permits issued this month", "/support-staff/exam-permits",
                "SELECT COUNT(*) FROM dbo.ExamPermitIssues WHERE IssuedAt >= DATEFROMPARTS(YEAR(SYSUTCDATETIME()), MONTH(SYSUTCDATETIME()), 1)"),
        },
        "Accounting" => new[]
        {
            new Figure("Payments waiting for verification", "/accounting/payments", "SELECT COUNT(*) FROM dbo.ExamPayments WHERE Status = N'Pending'"),
            new Figure("Payments verified this month", "/accounting/payments",
                "SELECT COUNT(*) FROM dbo.ExamPayments WHERE Status = N'Verified' AND VerifiedAt >= DATEFROMPARTS(YEAR(SYSUTCDATETIME()), MONTH(SYSUTCDATETIME()), 1)"),
        },
        "AcademicHead" => new[]
        {
            new Figure("Passed, waiting for an interview date", "/academic-head/interviews",
                "SELECT COUNT(*) FROM dbo.AdmissionApplications a WHERE a.IsArchived = 0 AND a.Status = N'Registration' AND a.Department = " + InMyDepartment +
                " AND NOT EXISTS (SELECT 1 FROM dbo.InterviewSchedules i WHERE i.ApplicationId = a.ApplicationId)"),
            new Figure("Scholarship decisions to make", "/academic-head/scholarships",
                "SELECT COUNT(*) FROM dbo.ScholarshipApplications s JOIN dbo.vw_ApplicantDepartments d ON d.UserId = s.UserId WHERE s.IsArchived = 0 AND s.Status = N'Result' AND d.Department = " + InMyDepartment),
        },
        _ => Array.Empty<Figure>(),
    };

    private readonly IDbConnectionFactory _connectionFactory;

    public HighlightsRepository(IDbConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory;
    }

    public async Task<IReadOnlyList<DashboardHighlight>> GetAsync(string role, Guid userId, CancellationToken cancellationToken = default)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync(cancellationToken);

        var highlights = new List<DashboardHighlight>();
        foreach (var figure in For(role))
        {
            await using var command = new SqlCommand(figure.CountSql, connection);
            if (figure.CountSql.Contains("@UserId", StringComparison.Ordinal))
            {
                command.Parameters.Add(new SqlParameter("@UserId", SqlDbType.UniqueIdentifier) { Value = userId });
            }

            highlights.Add(new DashboardHighlight
            {
                Label = figure.Label,
                Link = figure.Link,
                Value = (int)(await command.ExecuteScalarAsync(cancellationToken))!,
            });
        }

        return highlights;
    }
}
