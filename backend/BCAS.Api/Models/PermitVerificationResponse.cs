namespace BCAS.Api.Models;

/// <summary>What staff learn when they check a permit's number and verification code.</summary>
public class PermitVerificationResponse
{
    /// <summary>True only when the permit exists, is released, and the code is the one the system printed on it.</summary>
    public bool Authentic { get; set; }

    public string Message { get; set; } = string.Empty;

    // The holder's details are only filled in for an authentic permit.
    public Guid? UserId { get; set; }
    public string? PermitNumber { get; set; }
    public string? ApplicantName { get; set; }
    public string? ExamType { get; set; }
    public DateOnly? ExamDate { get; set; }
    public TimeOnly? ExamTime { get; set; }
    public string? LevelApplying { get; set; }
    public string? ControlNumber { get; set; }
}
