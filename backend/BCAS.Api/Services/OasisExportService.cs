using BCAS.Api.Constants;
using BCAS.Api.Data;

namespace BCAS.Api.Services;

/// <summary>
/// A file of the applicants who are ready for enrollment, laid out for importing into OASIS, the school's enrollment system.
/// The system itself isn't linked to OASIS yet; this is the hand-over until its import format or API is settled.
/// </summary>
public interface IOasisExportService
{
    Task<byte[]> ExportAsync(string? academicYear, CancellationToken cancellationToken = default);
}

public class OasisExportService : IOasisExportService
{
    private readonly IOasisExportRepository _repository;

    public OasisExportService(IOasisExportRepository repository)
    {
        _repository = repository;
    }

    public static readonly IReadOnlyList<string> Headers = new[]
    {
        "Application No.", "Last Name", "First Name", "Birth Date", "Sex", "Contact Number", "Email", "Address",
        "Department", "Program / Course", "Year Level", "Term", "Academic Year", "Application Type", "Previous School",
        "Parent / Guardian", "Parent / Guardian Phone",
    };

    public async Task<byte[]> ExportAsync(string? academicYear, CancellationToken cancellationToken = default)
    {
        var applicants = await _repository.GetApprovedAsync(string.IsNullOrWhiteSpace(academicYear) ? null : academicYear.Trim(), cancellationToken);

        var rows = applicants.Select(a => (IReadOnlyList<string>)new List<string>
        {
            ApplicationNumbers.Format(a.ApplicationSeq, a.SubmittedAt),
            a.LastName,
            a.FirstName,
            a.BirthDate?.ToString("yyyy-MM-dd") ?? string.Empty,
            a.Sex ?? string.Empty,
            a.ContactNumber ?? string.Empty,
            a.Email,
            a.Address ?? string.Empty,
            a.Department ?? string.Empty,
            a.CourseAppliedFor,
            a.YearLevel ?? string.Empty,
            a.AcademicTerm ?? string.Empty,
            a.AcademicYear ?? string.Empty,
            a.ApplicationType,
            a.PreviousSchool,
            a.GuardianName ?? string.Empty,
            a.GuardianPhone ?? string.Empty,
        }).ToList();

        var title = string.IsNullOrWhiteSpace(academicYear)
            ? "Applicants ready for enrollment (OASIS import)"
            : $"Applicants ready for enrollment, academic year {academicYear.Trim()} (OASIS import)";
        return XlsxWriter.Write("For OASIS", Headers, rows, XlsxWriter.Letterhead(title, DateTime.UtcNow.AddHours(8)));
    }
}
