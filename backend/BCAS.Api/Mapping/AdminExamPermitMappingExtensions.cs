using BCAS.Api.Models;
using BCAS.Api.Services;

namespace BCAS.Api.Mapping;

public static class AdminExamPermitMappingExtensions
{
    public static AdminExamPermitListItemResponse ToAdminListItemResponse(this AdminExamPermitCandidate candidate, bool documentsVerified) => new()
    {
        UserId = candidate.UserId,
        ApplicantName = candidate.ApplicantName,
        ApplicantEmail = candidate.ApplicantEmail,
        // Derived from the surrogate id, same convention as the applicant-facing permit.
        PermitNumber = $"EP-{candidate.ExamScheduleSelectionId:D6}",
        DayType = candidate.DayType,
        ExamDate = candidate.ExamDate,
        ExamTime = candidate.ExamTime,
        DocumentsVerified = documentsVerified,
        IsReleased = candidate.IsPermitReleased,
        PermitsIssued = candidate.PermitsIssued,
        ReleasedAt = candidate.PermitReleasedAt,
        ExamType = candidate.ExamType,
        ExamFee = candidate.ExamFee,
        InvoiceNumber = candidate.InvoiceNumber,
        SchoolLastAttended = candidate.SchoolLastAttended,
        LevelApplying = candidate.LevelApplying,
        Program = candidate.Program,
        ControlNumber = $"CN-{candidate.ExamDate:yyyyMMdd}-{candidate.ExamScheduleSelectionId:D4}",
        VerificationCode = candidate.IsPermitReleased ? PermitAuthenticity.CodeFor(candidate.UserId, $"EP-{candidate.ExamScheduleSelectionId:D6}") : string.Empty,
    };
}
