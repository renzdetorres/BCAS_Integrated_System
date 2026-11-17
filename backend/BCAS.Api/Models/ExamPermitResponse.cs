namespace BCAS.Api.Models;

public class ExamPermitResponse
{
    public string PermitNumber { get; set; } = string.Empty;
    public int ExamScheduleId { get; set; }
    public string DayType { get; set; } = string.Empty;
    public DateOnly ExamDate { get; set; }
    public TimeOnly ExamTime { get; set; }
    public DateTime IssuedAt { get; set; }
    public string ApplicantName { get; set; } = string.Empty;
    public string ExamType { get; set; } = "Entrance Exam";
    public decimal? ExamFee { get; set; }
    public string? InvoiceNumber { get; set; }
    public string? SchoolLastAttended { get; set; }
    public string? LevelApplying { get; set; }
    public string? Program { get; set; }
    public string? ApplicationNumber { get; set; }

    /// <summary>Printed on the permit and checked at the exam room door.</summary>
    public string ControlNumber { get; set; } = string.Empty;

    /// <summary>Printed on the permit so staff can confirm at the door that it is genuine (see PermitAuthenticity).</summary>
    public string VerificationCode { get; set; } = string.Empty;
}
