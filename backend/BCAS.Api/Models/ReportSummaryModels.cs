using System.ComponentModel.DataAnnotations;

namespace BCAS.Api.Models;

public class YearComparisonRow
{
    /// <summary>For example 2026-2027.</summary>
    public string SchoolYear { get; set; } = string.Empty;
    public int AdmissionApplications { get; set; }
    public int PassedExam { get; set; }
    public int Approved { get; set; }
    public int ScholarshipApplicants { get; set; }
    public int ScholarshipGrantees { get; set; }
}

public class ReportScheduleResponse
{
    /// <summary>Off, Weekly or Monthly.</summary>
    public string Frequency { get; set; } = "Off";

    public DateTime? LastSentAt { get; set; }
}

public class SetReportScheduleRequest
{
    [Required]
    [RegularExpression("^(Off|Weekly|Monthly)$", ErrorMessage = "Choose Off, Weekly or Monthly.")]
    public string? Frequency { get; set; }
}
