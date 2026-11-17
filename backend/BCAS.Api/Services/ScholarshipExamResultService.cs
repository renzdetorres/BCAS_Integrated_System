using BCAS.Api.Constants;
using BCAS.Api.Data;
using BCAS.Api.Exceptions;
using BCAS.Api.Models;

namespace BCAS.Api.Services;

/// <summary>
/// The scholarship exam's side of the staff Exam Results list. It follows the entrance exam's rule: the Evaluator
/// records a raw score and the result follows from the passing score, then Support Staff release it. Unlike the
/// entrance exam there are no retakes, so a score below the passing score is Failed.
/// </summary>
public interface IScholarshipExamResultService
{
    Task<IReadOnlyList<ExamResultQueueItem>> GetQueueAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Records the raw score of a scholarship applicant who has taken the exam and works out Passed or Failed. The
    /// applicant is not told yet and the application does not move. Recording again before the release corrects it.
    /// </summary>
    Task<ExamResultQueueItem> RecordAsync(Guid applicationId, RecordExamResultRequest request, Guid recordedByUserId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Releases a recorded result to the applicant: Passed qualifies them for the interview and essay, Failed closes the
    /// scholarship and points them to regular admission.
    /// </summary>
    Task<ExamResultQueueItem> ReleaseAsync(Guid applicationId, Guid releasedByUserId, CancellationToken cancellationToken = default);
}

public class ScholarshipExamResultService : IScholarshipExamResultService
{
    private readonly IScholarshipExamResultRepository _repository;
    private readonly IAdminApplicationsService _applicationsService;
    private readonly IUserRepository _userRepository;
    private readonly INotificationDispatchService _notifications;
    private readonly ISchoolConfigService _schoolConfig;
    private readonly ILogger<ScholarshipExamResultService> _logger;

    public ScholarshipExamResultService(
        IScholarshipExamResultRepository repository,
        IAdminApplicationsService applicationsService,
        IUserRepository userRepository,
        INotificationDispatchService notifications,
        ISchoolConfigService schoolConfig,
        ILogger<ScholarshipExamResultService> logger)
    {
        _repository = repository;
        _applicationsService = applicationsService;
        _userRepository = userRepository;
        _notifications = notifications;
        _schoolConfig = schoolConfig;
        _logger = logger;
    }

    public Task<IReadOnlyList<ExamResultQueueItem>> GetQueueAsync(CancellationToken cancellationToken = default) =>
        _repository.GetQueueAsync(cancellationToken);

    /// <summary>Passed when the score reaches the passing score, otherwise Failed (the scholarship exam has no retakes).</summary>
    public static string Decide(decimal score, decimal passingScore) => score >= passingScore ? "Passed" : "Failed";

    public async Task<ExamResultQueueItem> RecordAsync(
        Guid applicationId, RecordExamResultRequest request, Guid recordedByUserId, CancellationToken cancellationToken = default)
    {
        var settings = await _schoolConfig.GetAllAsync(cancellationToken);
        var totalItems = int.Parse(settings[SchoolConfigKeys.ExamTotalItems]);
        var passingScore = decimal.Parse(settings[SchoolConfigKeys.ExamPassingScore]);

        var score = request.Score ?? throw new AdmissionStepException("Enter the applicant's raw score.");
        if (score < 0 || score > totalItems)
        {
            throw new AdmissionStepException($"The raw score must be between 0 and {totalItems}, the number of items on the exam.");
        }

        var item = await _repository.GetQueueItemAsync(applicationId, cancellationToken)
            ?? throw new ApplicationNotFoundException(applicationId);

        if (item.ReleasedAt is not null)
        {
            throw new AdmissionStepException("This result has already been released to the applicant.");
        }

        if (item.ApplicationStatus != "ExamDone")
        {
            throw new AdmissionStepException(
                "A result can only be recorded for an applicant who has taken the scholarship exam. Mark their exam as done first.");
        }

        var result = Decide(score, passingScore);
        var remarks = string.IsNullOrWhiteSpace(request.Remarks) ? null : request.Remarks.Trim();

        var corrected = await _repository.UpdatePendingAsync(applicationId, result, score, remarks, recordedByUserId, cancellationToken);
        if (!corrected)
        {
            await _repository.InsertAsync(applicationId, result, score, remarks, recordedByUserId, cancellationToken);
        }

        _logger.LogInformation("Scholarship exam score recorded for application {ApplicationId} by {UserId} (result {Result}, awaiting release)", applicationId, recordedByUserId, result);
        return (await _repository.GetQueueItemAsync(applicationId, cancellationToken))!;
    }

    public async Task<ExamResultQueueItem> ReleaseAsync(Guid applicationId, Guid releasedByUserId, CancellationToken cancellationToken = default)
    {
        var item = await _repository.GetQueueItemAsync(applicationId, cancellationToken)
            ?? throw new ApplicationNotFoundException(applicationId);

        if (item.Result is null || item.ReleasedAt is not null)
        {
            throw new AdmissionStepException(
                item.ReleasedAt is not null
                    ? "This result has already been released to the applicant."
                    : "There is no recorded score to release yet. The Evaluator records the score first.");
        }

        var result = item.Result;

        // A failed exam closes the scholarship and points the applicant to regular admission; a pass stays in
        // Evaluation, where the interview and essay come next.
        if (result == "Failed")
        {
            await _applicationsService.UpdateStatusAsync(
                applicationId,
                new UpdateApplicationStatusRequest
                {
                    Category = "Scholarship",
                    Status = "Rejected",
                    Remarks = "Scholarship exam not passed. Proceed with the regular admission process." + (item.Remarks is null ? string.Empty : $" {item.Remarks}"),
                    SuppressNotification = true,
                },
                releasedByUserId,
                cancellationToken);
        }

        await _repository.ReleaseAsync(applicationId, cancellationToken);

        var applicant = await _userRepository.GetByIdAsync(item.UserId, cancellationToken);
        if (applicant is not null)
        {
            await _notifications.NotifyScholarshipExamResultAsync(
                item.UserId, applicant.Email, applicant.FirstName, result == "Passed", item.CourseAppliedFor, cancellationToken);
        }

        _logger.LogInformation("Scholarship exam result {Result} released for application {ApplicationId} by {UserId}", result, applicationId, releasedByUserId);
        return (await _repository.GetQueueItemAsync(applicationId, cancellationToken))!;
    }
}
