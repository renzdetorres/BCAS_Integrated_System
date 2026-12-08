namespace BCAS.Api.Models;

public class AdminExamPermitListItemResponse
{
    public Guid UserId { get; set; }
    public string ApplicantName { get; set; } = string.Empty;
    public string ApplicantEmail { get; set; } = string.Empty;
    public string PermitNumber { get; set; } = string.Empty;
    public string DayType { get; set; } = string.Empty;
    public DateOnly ExamDate { get; set; }
    public TimeOnly ExamTime { get; set; }
    public bool DocumentsVerified { get; set; }
    public bool IsReleased { get; set; }
    public int PermitsIssued { get; set; }
    public DateTime? ReleasedAt { get; set; }
    public string ExamType { get; set; } = "Entrance Exam";
    public decimal? ExamFee { get; set; }
    public string? InvoiceNumber { get; set; }
    public string? SchoolLastAttended { get; set; }
    public string? LevelApplying { get; set; }
    public string? Program { get; set; }

    /// <summary>Printed on the permit and on the exam roster.</summary>
    public string ControlNumber { get; set; } = string.Empty;

    /// <summary>The code printed on a released permit; empty until it is released.</summary>
    public string VerificationCode { get; set; } = string.Empty;
}
