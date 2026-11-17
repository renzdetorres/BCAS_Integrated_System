using BCAS.Api.Models;
using BCAS.Api.Services;

namespace BCAS.Api.Mapping;

public static class ExamPermitMappingExtensions
{
    public static ExamPermitResponse ToPermitResponse(this ExamScheduleSelection selection) => new()
    {
        // Derived from the surrogate id rather than stored, so there's no
        // separate counter to keep in sync with ExamScheduleSelections.
        PermitNumber = $"EP-{selection.ExamScheduleSelectionId:D6}",
        ExamScheduleId = selection.ExamScheduleId,
        DayType = selection.DayType,
        ExamDate = selection.ExamDate,
        ExamTime = selection.ExamTime,
        // Guaranteed non-null - the caller only reaches this once the permit is released.
        IssuedAt = selection.PermitReleasedAt!.Value,
        ApplicantName = selection.ApplicantName,
        ExamType = selection.ExamType,
        ExamFee = selection.ExamFee,
        InvoiceNumber = selection.InvoiceNumber,
        SchoolLastAttended = selection.SchoolLastAttended,
        LevelApplying = selection.LevelApplying,
        Program = selection.Program,
        ApplicationNumber = selection.ApplicationNumber,
        ControlNumber = $"CN-{selection.ExamDate:yyyyMMdd}-{selection.ExamScheduleSelectionId:D4}",
        VerificationCode = PermitAuthenticity.CodeFor(selection.UserId, $"EP-{selection.ExamScheduleSelectionId:D6}"),
    };

    public static ExamRescheduleRequestResponse ToResponse(this ExamRescheduleRequest request) => new()
    {
        RequestId = request.RequestId,
        Reason = request.Reason,
        Status = request.Status,
        SubmittedAt = request.SubmittedAt,
    };
}
