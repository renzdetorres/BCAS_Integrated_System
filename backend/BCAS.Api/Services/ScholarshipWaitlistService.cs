using BCAS.Api.Data;
using BCAS.Api.Exceptions;

namespace BCAS.Api.Services;

public interface IScholarshipWaitlistService
{
    /// <summary>
    /// Moves waiting applicants up into any free places, longest wait first, and tells them. Call it after anything that
    /// can free a place: a rejection, more slots, or a scholarship switched back on. Never throws.
    /// </summary>
    Task FillFreeSlotsAsync(Guid? actedByUserId, CancellationToken cancellationToken = default);
}

public class ScholarshipWaitlistService : IScholarshipWaitlistService
{
    private readonly IScholarshipWaitlistRepository _waitlist;
    private readonly IScholarshipApplicationRepository _applications;
    private readonly IApplicationStatusHistoryRepository _history;
    private readonly IUserRepository _users;
    private readonly INotificationDispatchService _notifications;
    private readonly ILogger<ScholarshipWaitlistService> _logger;

    public ScholarshipWaitlistService(
        IScholarshipWaitlistRepository waitlist,
        IScholarshipApplicationRepository applications,
        IApplicationStatusHistoryRepository history,
        IUserRepository users,
        INotificationDispatchService notifications,
        ILogger<ScholarshipWaitlistService> logger)
    {
        _waitlist = waitlist;
        _applications = applications;
        _history = history;
        _users = users;
        _notifications = notifications;
        _logger = logger;
    }

    public async Task FillFreeSlotsAsync(Guid? actedByUserId, CancellationToken cancellationToken = default)
    {
        try
        {
            foreach (var applicationId in await _waitlist.GetQueueAsync(cancellationToken))
            {
                try
                {
                    var promoted = await _applications.PromoteFromWaitlistAsync(applicationId, cancellationToken);
                    if (promoted is null) continue;

                    await _history.InsertAsync(
                        applicationId, "Scholarship", "Waitlisted", "Submitted", "A slot opened.", actedByUserId, cancellationToken);
                    var applicant = await _users.GetByIdAsync(promoted.UserId, cancellationToken);
                    if (applicant is not null)
                    {
                        await _notifications.NotifyScholarshipWaitlistPromotedAsync(
                            promoted.UserId, applicant.Email, applicant.FirstName, promoted.ScholarshipName, cancellationToken);
                    }
                }
                catch (ScholarshipNotAvailableException)
                {
                    // Still full (its scholarship or its level): the next one in line may be for another.
                }
            }
        }
        catch (Exception ex)
        {
            // The action that freed the place has already succeeded and must not report a failure.
            _logger.LogError(ex, "Could not move the scholarship waitlist forward");
        }
    }
}
