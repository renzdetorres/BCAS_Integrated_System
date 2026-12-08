using BCAS.Api.Constants;
using BCAS.Api.Data;
using BCAS.Api.Exceptions;
using BCAS.Api.Models;

namespace BCAS.Api.Services;

/// <summary>A staff action on an admission can't be done in the application's current state.</summary>
public class AdmissionStepException : Exception
{
    public AdmissionStepException(string message)
        : base(message)
    {
    }
}

public interface IExamResultService
{
    Task<IReadOnlyList<ExamResultQueueItem>> GetQueueAsync(CancellationToken cancellationToken = default);

    Task<ExamScoringRulesResponse> GetRulesAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Records the applicant's raw entrance exam score (the Evaluator's step) and works out the result from it
    /// (see ExamScoring). The applicant is not told yet and the application does not move: the score waits
    /// for Support Staff to release it. Recording again before the release corrects the score.
    /// </summary>
    Task<ExamResultQueueItem> RecordAsync(Guid applicationId, RecordExamResultRequest request, Guid recordedByUserId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Releases a recorded result to the applicant (the Support Staff's step) and moves the application on:
    /// Passed to the interview, Failed to a closed application, Retake back to choosing a new exam schedule.
    /// </summary>
    Task<ExamResultQueueItem> ReleaseAsync(Guid applicationId, Guid releasedByUserId, CancellationToken cancellationToken = default);

    Task<MyExamResultResponse> GetMyResultAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Corrects a score after it was released (a typing mistake found later). A reason is required and is kept in the
    /// history. The corrected score must lead to the same result, because the application has already moved on.
    /// </summary>
    Task<ExamResultQueueItem> CorrectAsync(Guid applicationId, CorrectExamResultRequest request, Guid correctedByUserId, CancellationToken cancellationToken = default);

    /// <summary>Everything that happened to this applicant's score: recorded, corrected, released.</summary>
    Task<IReadOnlyList<ExamScoreChangeResponse>> GetHistoryAsync(Guid applicationId, CancellationToken cancellationToken = default);

    /// <summary>Tells the department's Academic Heads that this applicant passed and can be scheduled for an interview.</summary>
    Task NotifyDepartmentHeadsOfPassAsync(Guid applicationId, CancellationToken cancellationToken = default);
}

public class ExamResultService : IExamResultService
{
    private readonly IExamResultRepository _repository;
    private readonly IAdminApplicationsService _applicationsService;
    private readonly IAdmissionApplicationRepository _applicationRepository;
    private readonly IExamScheduleRepository _examScheduleRepository;
    private readonly IUserRepository _userRepository;
    private readonly INotificationDispatchService _notifications;
    private readonly IInterviewRepository _interviewRepository;
    private readonly ISchoolConfigService _schoolConfig;
    private readonly IExamScoreChangeRepository _changes;
    private readonly ILogger<ExamResultService> _logger;

    public ExamResultService(
        IExamResultRepository repository,
        IAdminApplicationsService applicationsService,
        IAdmissionApplicationRepository applicationRepository,
        IExamScheduleRepository examScheduleRepository,
        IUserRepository userRepository,
        INotificationDispatchService notifications,
        IInterviewRepository interviewRepository,
        ISchoolConfigService schoolConfig,
        IExamScoreChangeRepository changes,
        ILogger<ExamResultService> logger)
    {
        _changes = changes;
        _interviewRepository = interviewRepository;
        _schoolConfig = schoolConfig;
        _repository = repository;
        _applicationsService = applicationsService;
        _applicationRepository = applicationRepository;
        _examScheduleRepository = examScheduleRepository;
        _userRepository = userRepository;
        _notifications = notifications;
        _logger = logger;
    }

    public Task<IReadOnlyList<ExamResultQueueItem>> GetQueueAsync(CancellationToken cancellationToken = default) =>
        _repository.GetQueueAsync(cancellationToken);

    public async Task<ExamScoringRulesResponse> GetRulesAsync(CancellationToken cancellationToken = default)
    {
        var all = await _schoolConfig.GetAllAsync(cancellationToken);
        return new ExamScoringRulesResponse
        {
            TotalItems = int.Parse(all[SchoolConfigKeys.ExamTotalItems]),
            PassingScore = decimal.Parse(all[SchoolConfigKeys.ExamPassingScore]),
            MaxRetakes = int.Parse(all[SchoolConfigKeys.ExamMaxRetakes]),
        };
    }

    public async Task<ExamResultQueueItem> RecordAsync(
        Guid applicationId, RecordExamResultRequest request, Guid recordedByUserId, CancellationToken cancellationToken = default)
    {
        var rules = await GetRulesAsync(cancellationToken);
        var score = request.Score ?? throw new AdmissionStepException("Enter the applicant's raw score.");
        if (score < 0 || score > rules.TotalItems)
        {
            throw new AdmissionStepException($"The raw score must be between 0 and {rules.TotalItems}, the number of items on the exam.");
        }

        var item = await _repository.GetQueueItemAsync(applicationId, cancellationToken)
            ?? throw new ApplicationNotFoundException(applicationId);

        if (item.ApplicationStatus != "ExamDone")
        {
            throw new AdmissionStepException(
                "A result can only be recorded for an applicant who has taken the exam. Mark their exam as done first.");
        }

        // Only released attempts count towards the retake limit; an unreleased score is replaced, not added to.
        var existing = await _repository.GetByUserIdAsync(item.UserId, cancellationToken);
        var attemptNumber = existing.Count(a => a.ReleasedAt is not null) + 1;
        var result = ExamScoring.Decide(score, attemptNumber, rules);

        var remarks = string.IsNullOrWhiteSpace(request.Remarks) ? null : request.Remarks.Trim();
        var examDate = await _repository.GetBookedExamDateAsync(item.UserId, cancellationToken);
        var previousResult = item.Result;
        var previousScore = item.Score;
        var corrected = await _repository.UpdatePendingAsync(applicationId, result, score, remarks, examDate, recordedByUserId, cancellationToken);
        if (!corrected)
        {
            await _repository.InsertAsync(applicationId, item.UserId, result, score, remarks, examDate, recordedByUserId, cancellationToken);
        }

        await _changes.AddAsync(
            applicationId, ExamTypes.Entrance, corrected ? "Corrected" : "Recorded",
            corrected ? previousScore : null, score, corrected ? previousResult : null, result, remarks, recordedByUserId, cancellationToken);

        // A passing score sends the applicant to their department's Academic Head straight away, so the interview can be
        // scheduled before the result is released. (Once per pass: correcting a score that already passed sends nothing more.)
        if (result == "Passed" && previousResult != "Passed")
        {
            await NotifyAcademicHeadsAsync(item, cancellationToken);
        }

        _logger.LogInformation("Exam score recorded for application {ApplicationId} by {UserId} (result {Result}, awaiting release)", applicationId, recordedByUserId, result);

        // Support Staff encode scores and the applicant is told in the same step, unless they chose to hold it for review.
        if (request.ReleaseNow)
        {
            return await ReleaseAsync(applicationId, recordedByUserId, cancellationToken);
        }

        return (await _repository.GetQueueItemAsync(applicationId, cancellationToken))!;
    }

    public async Task<ExamResultQueueItem> CorrectAsync(
        Guid applicationId, CorrectExamResultRequest request, Guid correctedByUserId, CancellationToken cancellationToken = default)
    {
        var rules = await GetRulesAsync(cancellationToken);
        var score = request.Score ?? throw new AdmissionStepException("Enter the corrected raw score.");
        if (score < 0 || score > rules.TotalItems)
        {
            throw new AdmissionStepException($"The raw score must be between 0 and {rules.TotalItems}, the number of items on the exam.");
        }

        var reason = request.Reason?.Trim();
        if (string.IsNullOrEmpty(reason))
        {
            throw new AdmissionStepException("Say why the score is being corrected.");
        }

        var item = await _repository.GetQueueItemAsync(applicationId, cancellationToken)
            ?? throw new ApplicationNotFoundException(applicationId);

        if (item.Result is null || item.ReleasedAt is null)
        {
            throw new AdmissionStepException("Only a score that was already released needs a correction. Record the score again instead.");
        }

        var result = ExamScoring.Decide(score, item.Attempts, rules);
        if (result != item.Result)
        {
            throw new AdmissionStepException(
                $"A score of {score:0.##} would change the result from {item.Result} to {result}, but the application has already moved on. " +
                "Only a correction that keeps the same result can be made here.");
        }

        var oldScore = item.Score;
        await _repository.CorrectReleasedAsync(applicationId, result, score, correctedByUserId, cancellationToken);
        await _changes.AddAsync(applicationId, ExamTypes.Entrance, "CorrectedAfterRelease", oldScore, score, item.Result, result, reason, correctedByUserId, cancellationToken);

        var applicant = await _userRepository.GetByIdAsync(item.UserId, cancellationToken);
        if (applicant is not null)
        {
            await _notifications.NotifyStaffMessageAsync(
                item.UserId, applicant.Email, applicant.FirstName,
                "Your entrance exam score was corrected",
                $"Your entrance exam score was corrected from {oldScore:0.##} to {score:0.##}. Your result is still {result}.",
                cancellationToken);
        }

        _logger.LogInformation("Released exam score corrected for application {ApplicationId} by {UserId}", applicationId, correctedByUserId);
        return (await _repository.GetQueueItemAsync(applicationId, cancellationToken))!;
    }

    public Task<IReadOnlyList<ExamScoreChangeResponse>> GetHistoryAsync(Guid applicationId, CancellationToken cancellationToken = default) =>
        _changes.GetAsync(applicationId, ExamTypes.Entrance, cancellationToken);

    public async Task<ExamResultQueueItem> ReleaseAsync(Guid applicationId, Guid releasedByUserId, CancellationToken cancellationToken = default)
    {
        var item = await _repository.GetQueueItemAsync(applicationId, cancellationToken)
            ?? throw new ApplicationNotFoundException(applicationId);

        if (item.Result is null || item.ReleasedAt is not null || item.ApplicationStatus != "ExamDone")
        {
            throw new AdmissionStepException(
                item.ReleasedAt is not null
                    ? "This result has already been released to the applicant."
                    : "There is no recorded score to release yet. Record the score first.");
        }

        var result = item.Result;
        var remarks = item.Remarks;

        // Move the application along. The more specific notification below replaces the generic one.
        var nextStatus = result switch
        {
            "Passed" => "Registration",
            "Failed" => "Rejected",
            _ => "DocumentsCleared",
        };
        await _applicationsService.UpdateStatusAsync(
            applicationId,
            new UpdateApplicationStatusRequest
            {
                Category = "Admission",
                Status = nextStatus,
                Remarks = $"Entrance exam result: {result}" + (remarks is null ? string.Empty : $". {remarks}"),
                SuppressNotification = true,
            },
            releasedByUserId,
            cancellationToken);

        await _repository.ReleaseAsync(applicationId, cancellationToken);
        await _changes.AddAsync(applicationId, ExamTypes.Entrance, "Released", item.Score, item.Score, result, result, null, releasedByUserId, cancellationToken);

        // A retake starts over at choosing a slot, so the old booking (and its permit) goes.
        if (result == "Retake")
        {
            await _examScheduleRepository.DeleteSelectionAsync(item.UserId, cancellationToken);
        }

        var applicant = await _userRepository.GetByIdAsync(item.UserId, cancellationToken);
        if (applicant is not null)
        {
            await _notifications.NotifyExamResultAsync(item.UserId, applicant.Email, applicant.FirstName, result, cancellationToken);

            // The interview schedule the Academic Head set beforehand goes out with the result, so a passed applicant
            // gets everything at once and doesn't have to wait for a second message.
            if (result == "Passed" && item.InterviewDate is not null && item.InterviewTime is not null && item.InterviewLocation is not null)
            {
                await _notifications.NotifyInterviewScheduledAsync(
                    item.UserId, applicant.Email, applicant.FirstName, item.InterviewDate.Value, item.InterviewTime.Value, item.InterviewLocation, null, cancellationToken);
            }
        }

        _logger.LogInformation("Exam result {Result} released for application {ApplicationId} by {UserId}", result, applicationId, releasedByUserId);
        return (await _repository.GetQueueItemAsync(applicationId, cancellationToken))!;
    }

    public async Task NotifyDepartmentHeadsOfPassAsync(Guid applicationId, CancellationToken cancellationToken = default)
    {
        var item = await _repository.GetQueueItemAsync(applicationId, cancellationToken);
        if (item is not null)
        {
            await NotifyAcademicHeadsAsync(item, cancellationToken);
        }
    }

    /// <summary>Tells the active Academic Heads of the applicant's department that someone passed and is ready to be scheduled.</summary>
    private async Task NotifyAcademicHeadsAsync(ExamResultQueueItem item, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(item.Department)) return;

        try
        {
            var heads = (await _userRepository.GetAllAsync(cancellationToken))
                .Where(u => u.IsActive && u.RoleName == "AcademicHead" && string.Equals(u.Department, item.Department, StringComparison.Ordinal));
            foreach (var head in heads)
            {
                await _notifications.NotifyStaffMessageAsync(
                    head.UserId,
                    head.Email,
                    head.FirstName,
                    "An applicant passed the exam: schedule the interview",
                    $"{item.ApplicantName} ({item.CourseAppliedFor}) passed the entrance exam. Open Interviews & Results to set the interview date, time and place. They will see the result and the schedule together once Support Staff release it.",
                    cancellationToken);
            }
        }
        catch (Exception ex)
        {
            // Telling the Academic Head must never stop the score from being recorded.
            _logger.LogWarning(ex, "Could not notify the Academic Head about application {ApplicationId}", item.ApplicationId);
        }
    }

    public async Task<MyExamResultResponse> GetMyResultAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var application = (await _applicationRepository.GetByUserIdAsync(userId, cancellationToken)).FirstOrDefault()
            ?? throw new NoAdmissionApplicationException();
        // A score the Evaluator has recorded stays hidden from the applicant until Support Staff release it.
        var attempts = (await _repository.GetByUserIdAsync(userId, cancellationToken)).Where(a => a.ReleasedAt is not null).ToList();
        var latest = attempts.FirstOrDefault();

        var history = attempts
            .Select(a => new ExamAttemptResponse { Attempt = a.Attempt, Result = a.Result, Score = a.Score, ExamDate = a.ExamDate, RecordedAt = a.RecordedAt })
            .ToList();

        if (latest is null || (application.Status == "ExamDone"))
        {
            return new MyExamResultResponse
            {
                Status = "Waiting",
                NextStep = application.Status == "ExamDone"
                    ? "You took the entrance exam. Your result will be released here and sent to you by email."
                    : "Your result appears here after you take the entrance exam.",
                NextStepPath = application.Status == "ExamDone" ? null : "/exam-schedule",
                History = history,
            };
        }

        var response = new MyExamResultResponse
        {
            Status = latest.Result,
            Score = latest.Score,
            Remarks = latest.Remarks,
            ReleasedAt = latest.ReleasedAt,
            Attempt = latest.Attempt,
            History = history,
        };

        switch (latest.Result)
        {
            case "Passed":
                response.NextStep = "You passed the entrance exam. Your interview is next.";
                response.NextStepPath = "/interview";
                break;
            case "Retake":
                response.NextStep = application.Status == "DocumentsCleared"
                    ? "You need to retake the entrance exam. Choose a new exam schedule."
                    : "You need to retake the entrance exam. Your new schedule is shown on your exam permit.";
                response.NextStepPath = application.Status == "DocumentsCleared" ? "/exam-schedule" : "/exam-permit";
                break;
            default:
                // A Failed result on an application that is open again means a retake request was approved.
                if (application.Status is "DocumentsCleared" or "ExamScheduled")
                {
                    response.NextStep = application.Status == "DocumentsCleared"
                        ? "Your retake request was approved. Choose a new exam schedule."
                        : "Your retake request was approved. Your new schedule is shown on your exam permit.";
                    response.NextStepPath = application.Status == "DocumentsCleared" ? "/exam-schedule" : "/exam-permit";
                    break;
                }

                response.NextStep = "You did not pass the entrance exam. Contact the admissions office if you'd like to know what other options the school offers.";
                break;
        }

        return response;
    }
}
