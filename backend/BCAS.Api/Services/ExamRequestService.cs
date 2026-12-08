using BCAS.Api.Constants;
using BCAS.Api.Data;
using BCAS.Api.Exceptions;
using BCAS.Api.Models;

namespace BCAS.Api.Services;

public interface IExamRequestService
{
    Task<MyExamRequestsResponse> GetMineAsync(Guid userId, CancellationToken cancellationToken = default);

    Task<MyExamRequestsResponse> SubmitAsync(Guid userId, SubmitExamRequestRequest request, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ExamRequestResponse>> GetAllAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// The Admin's decision. An approved retake reopens the application so a new schedule can be booked; an approved
    /// appeal saves the re-checked score, and moves the applicant to the interview if it now passes.
    /// </summary>
    Task<ExamRequestResponse> DecideAsync(Guid requestId, DecideExamRequestRequest request, Guid decidedByUserId, CancellationToken cancellationToken = default);
}

public class ExamRequestService : IExamRequestService
{
    private readonly IExamRequestRepository _requests;
    private readonly IExamResultRepository _results;
    private readonly IAdmissionApplicationRepository _applications;
    private readonly IAdminApplicationsRepository _applicationStatuses;
    private readonly IApplicationStatusHistoryRepository _statusHistory;
    private readonly IExamScheduleRepository _schedules;
    private readonly IExamScoreChangeRepository _scoreChanges;
    private readonly IExamResultService _examResults;
    private readonly IUserRepository _users;
    private readonly INotificationDispatchService _notifications;
    private readonly ILogger<ExamRequestService> _logger;

    public ExamRequestService(
        IExamRequestRepository requests,
        IExamResultRepository results,
        IAdmissionApplicationRepository applications,
        IAdminApplicationsRepository applicationStatuses,
        IApplicationStatusHistoryRepository statusHistory,
        IExamScheduleRepository schedules,
        IExamScoreChangeRepository scoreChanges,
        IExamResultService examResults,
        IUserRepository users,
        INotificationDispatchService notifications,
        ILogger<ExamRequestService> logger)
    {
        _requests = requests;
        _results = results;
        _applications = applications;
        _applicationStatuses = applicationStatuses;
        _statusHistory = statusHistory;
        _schedules = schedules;
        _scoreChanges = scoreChanges;
        _examResults = examResults;
        _users = users;
        _notifications = notifications;
        _logger = logger;
    }

    public async Task<MyExamRequestsResponse> GetMineAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var (_, _, eligibility, mine) = await LoadAsync(userId, cancellationToken);
        return new MyExamRequestsResponse
        {
            CanRequestRetake = eligibility.CanRequestRetake,
            CanAppeal = eligibility.CanAppeal,
            Deadline = eligibility.Deadline,
            Requests = mine,
        };
    }

    public async Task<MyExamRequestsResponse> SubmitAsync(Guid userId, SubmitExamRequestRequest request, CancellationToken cancellationToken = default)
    {
        var reason = request.Reason?.Trim() ?? string.Empty;
        if (reason.Length < 10)
        {
            throw new AdmissionStepException("Explain your request in at least 10 characters.");
        }

        var (application, latest, eligibility, _) = await LoadAsync(userId, cancellationToken);
        var type = request.RequestType;
        var allowed = type == ExamRequestRules.Retake ? eligibility.CanRequestRetake : eligibility.CanAppeal;
        if (application is null || latest is null || !allowed)
        {
            throw new AdmissionStepException(
                $"This request isn't open to you. Requests are accepted for {ExamRequestRules.WindowDays} days after a result is released, " +
                "one per result; a retake request is only for a Failed result.");
        }

        if (!await _requests.InsertAsync(application.ApplicationId, userId, latest.ResultId, type!, reason, cancellationToken))
        {
            throw new AdmissionStepException("You have already sent a request about this result.");
        }

        await TellAdminsAsync(userId, type!, cancellationToken);
        return await GetMineAsync(userId, cancellationToken);
    }

    public Task<IReadOnlyList<ExamRequestResponse>> GetAllAsync(CancellationToken cancellationToken = default) =>
        _requests.GetAllAsync(cancellationToken);

    public async Task<ExamRequestResponse> DecideAsync(
        Guid requestId, DecideExamRequestRequest request, Guid decidedByUserId, CancellationToken cancellationToken = default)
    {
        var existing = await _requests.GetByIdAsync(requestId, cancellationToken)
            ?? throw new AdmissionStepException("That request no longer exists.");
        if (existing.Status != "Pending")
        {
            throw new AdmissionStepException("This request has already been decided.");
        }

        var note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim();

        if (request.Approve != true)
        {
            if (note is null)
            {
                throw new AdmissionStepException("Say why the request is rejected. The applicant sees this note.");
            }

            await ClaimAsync(requestId, "Rejected", note, decidedByUserId, cancellationToken);
            await TellApplicantAsync(existing, $"Your {existing.RequestType.ToLowerInvariant()} request was not approved. {note}", cancellationToken);
        }
        else if (existing.RequestType == ExamRequestRules.Retake)
        {
            await ApproveRetakeAsync(existing, note, decidedByUserId, cancellationToken);
        }
        else
        {
            await ApproveAppealAsync(existing, request.CorrectedScore, note, decidedByUserId, cancellationToken);
        }

        _logger.LogInformation("Exam request {RequestId} decided by {UserId} (approved: {Approved})", requestId, decidedByUserId, request.Approve);
        return (await _requests.GetByIdAsync(requestId, cancellationToken))!;
    }

    private async Task ApproveRetakeAsync(ExamRequestResponse existing, string? note, Guid decidedBy, CancellationToken cancellationToken)
    {
        var (_, status) = await EnsureStillCurrentAsync(existing, cancellationToken);

        await ClaimAsync(existing.RequestId, "Approved", note, decidedBy, cancellationToken);
        await MoveApplicationAsync(existing.ApplicationId, status, "DocumentsCleared", "Retake request approved.", decidedBy, cancellationToken);
        await DropEntranceBookingAsync(existing.UserId, cancellationToken);
        await TellApplicantAsync(
            existing,
            "Your retake request was approved. Open Exam Schedule and choose a new date." + (note is null ? string.Empty : $" {note}"),
            cancellationToken);
    }

    private async Task ApproveAppealAsync(
        ExamRequestResponse existing, decimal? correctedScore, string? note, Guid decidedBy, CancellationToken cancellationToken)
    {
        var rules = await _examResults.GetRulesAsync(cancellationToken);
        var score = correctedScore ?? throw new AdmissionStepException("Enter the score after checking it again.");
        if (score < 0 || score > rules.TotalItems)
        {
            throw new AdmissionStepException($"The raw score must be between 0 and {rules.TotalItems}.");
        }

        var (latest, status) = await EnsureStillCurrentAsync(existing, cancellationToken);
        if (score == latest.Score)
        {
            throw new AdmissionStepException("The score is unchanged. If the first score was right, reject the appeal instead.");
        }

        var newResult = ExamScoring.Decide(score, latest.Attempt, rules);
        if (newResult != latest.Result && newResult != "Passed")
        {
            throw new AdmissionStepException(
                $"A score of {score:0.##} would turn {latest.Result} into {newResult}. An appeal cannot leave the applicant worse off.");
        }

        await ClaimAsync(existing.RequestId, "Approved", note, decidedBy, cancellationToken);
        await _results.CorrectReleasedAsync(existing.ApplicationId, newResult, score, decidedBy, cancellationToken);
        await _scoreChanges.AddAsync(
            existing.ApplicationId, ExamTypes.Entrance, "CorrectedAfterRelease", latest.Score, score, latest.Result, newResult,
            "Appeal approved" + (note is null ? "." : $": {note}"), decidedBy, cancellationToken);

        if (newResult == "Passed")
        {
            await MoveApplicationAsync(existing.ApplicationId, status, "Registration", "Appeal approved: entrance exam passed.", decidedBy, cancellationToken);
            // A retake booked while waiting for the answer is no longer needed.
            if (latest.Result == "Retake")
            {
                await DropEntranceBookingAsync(existing.UserId, cancellationToken);
            }

            await _examResults.NotifyDepartmentHeadsOfPassAsync(existing.ApplicationId, cancellationToken);
        }

        await TellApplicantAsync(
            existing,
            $"Your appeal was approved. Your score is now {score:0.##} and your result is {newResult}." + (note is null ? string.Empty : $" {note}"),
            cancellationToken);
    }

    /// <summary>The request must still be about the newest attempt, and the application must not have moved on since.</summary>
    private async Task<(ExamResultRecord Latest, string Status)> EnsureStillCurrentAsync(ExamRequestResponse existing, CancellationToken cancellationToken)
    {
        var application = (await _applications.GetByUserIdAsync(existing.UserId, cancellationToken))
            .FirstOrDefault(a => a.ApplicationId == existing.ApplicationId);
        var latest = (await _results.GetByUserIdAsync(existing.UserId, cancellationToken))
            .FirstOrDefault(r => r.ApplicationId == existing.ApplicationId);

        if (application is null || latest is null || latest.ResultId != existing.ResultId
            || !ExamRequestRules.StillStandsAt(latest.Result, application.Status))
        {
            throw new AdmissionStepException("The application has moved on since this request was sent, so it can't be approved. Reject it with a note instead.");
        }

        return (latest, application.Status);
    }

    private async Task ClaimAsync(Guid requestId, string status, string? note, Guid decidedBy, CancellationToken cancellationToken)
    {
        if (!await _requests.DecideAsync(requestId, status, note, decidedBy, cancellationToken))
        {
            throw new AdmissionStepException("This request has already been decided.");
        }
    }

    // A closed application is final in the ordinary workflow, so an approved request writes the status directly and
    // keeps the usual history entry. This is the only way back from Rejected.
    private async Task MoveApplicationAsync(Guid applicationId, string from, string to, string remarks, Guid by, CancellationToken cancellationToken)
    {
        await _applicationStatuses.UpdateStatusAsync(applicationId, "Admission", to, remarks, cancellationToken);
        await _statusHistory.InsertAsync(applicationId, "Admission", from, to, remarks, by, cancellationToken);
    }

    private async Task DropEntranceBookingAsync(Guid userId, CancellationToken cancellationToken)
    {
        var booking = await _schedules.GetSelectionByUserIdAsync(userId, cancellationToken);
        if (booking is not null && booking.ExamType == ExamTypes.Entrance)
        {
            await _schedules.DeleteSelectionAsync(userId, cancellationToken);
        }
    }

    private async Task<(AdmissionApplication? Application, ExamResultRecord? Latest, ExamRequestRules.Eligibility Eligibility, IReadOnlyList<ExamRequestResponse> Mine)> LoadAsync(
        Guid userId, CancellationToken cancellationToken)
    {
        var application = (await _applications.GetByUserIdAsync(userId, cancellationToken)).FirstOrDefault();
        var latest = application is null
            ? null
            : (await _results.GetByUserIdAsync(userId, cancellationToken)).FirstOrDefault(r => r.ApplicationId == application.ApplicationId);
        var mine = await _requests.GetByUserIdAsync(userId, cancellationToken);
        var eligibility = ExamRequestRules.Check(
            latest, application?.Status ?? string.Empty, latest is not null && mine.Any(r => r.ResultId == latest.ResultId), DateTime.UtcNow);
        return (application, latest, eligibility, mine);
    }

    private async Task TellAdminsAsync(Guid applicantId, string type, CancellationToken cancellationToken)
    {
        try
        {
            var users = await _users.GetAllAsync(cancellationToken);
            var applicant = users.FirstOrDefault(u => u.UserId == applicantId);
            var name = applicant is null ? "An applicant" : $"{applicant.FirstName} {applicant.LastName}";
            foreach (var admin in users.Where(u => u.IsActive && u.RoleName == "Admin"))
            {
                await _notifications.NotifyStaffMessageAsync(
                    admin.UserId, admin.Email, admin.FirstName,
                    $"New {type.ToLowerInvariant()} request",
                    $"{name} sent a {type.ToLowerInvariant()} request about their entrance exam result. Open Retake & Appeal Requests to decide it.",
                    cancellationToken);
            }
        }
        catch (Exception ex)
        {
            // The request is saved; a failed notice must not report it as lost.
            _logger.LogWarning(ex, "Could not notify the Admin about a {Type} request", type);
        }
    }

    private async Task TellApplicantAsync(ExamRequestResponse existing, string message, CancellationToken cancellationToken)
    {
        try
        {
            var applicant = await _users.GetByIdAsync(existing.UserId, cancellationToken);
            if (applicant is not null)
            {
                await _notifications.NotifyStaffMessageAsync(
                    applicant.UserId, applicant.Email, applicant.FirstName,
                    $"Your {existing.RequestType.ToLowerInvariant()} request", message, cancellationToken);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not notify the applicant about exam request {RequestId}", existing.RequestId);
        }
    }
}
