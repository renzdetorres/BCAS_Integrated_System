using System.Text;
using BCAS.Api.Data;
using BCAS.Api.Models;

namespace BCAS.Api.Services;

/// <summary>Emails the Admins a short summary of the school years, weekly or monthly, when the Admin switched it on.</summary>
public class ScheduledReportService : BackgroundService
{
    private static readonly TimeSpan CheckInterval = TimeSpan.FromHours(6);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<ScheduledReportService> _logger;

    public ScheduledReportService(IServiceScopeFactory scopeFactory, ILogger<ScheduledReportService> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    /// <summary>Whether a summary is due. Weekly: seven days since the last one. Monthly: a new calendar month.</summary>
    public static bool IsDue(string frequency, DateTime? lastSentUtc, DateTime utcNow) => frequency switch
    {
        "Weekly" => lastSentUtc is null || utcNow - lastSentUtc.Value >= TimeSpan.FromDays(7),
        "Monthly" => lastSentUtc is null || (lastSentUtc.Value.Year, lastSentUtc.Value.Month) != (utcNow.Year, utcNow.Month),
        _ => false,
    };

    public static string Compose(IReadOnlyList<YearComparisonRow> years)
    {
        var body = new StringBuilder("BCAS admission and scholarship summary\n\n");
        foreach (var year in years.Take(3))
        {
            body.Append($"School year {year.SchoolYear}\n")
                .Append($"  Admission applications: {year.AdmissionApplications}\n")
                .Append($"  Passed the entrance exam: {year.PassedExam}\n")
                .Append($"  Approved: {year.Approved}\n")
                .Append($"  Scholarship applicants: {year.ScholarshipApplicants}\n")
                .Append($"  Scholarship grantees: {year.ScholarshipGrantees}\n\n");
        }

        if (years.Count == 0) body.Append("There are no applications yet.\n\n");
        return body.Append("Open Reports in the portal for the details.").ToString();
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(CheckInterval);
        do
        {
            try
            {
                await RunOnceAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Scheduled report run failed");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task RunOnceAsync(CancellationToken cancellationToken)
    {
        using var scope = _scopeFactory.CreateScope();
        var reports = scope.ServiceProvider.GetRequiredService<IReportSummaryRepository>();

        var schedule = await reports.GetScheduleAsync(cancellationToken);
        if (!IsDue(schedule.Frequency, schedule.LastSentAt, DateTime.UtcNow) || !await reports.ClaimSendAsync(schedule.LastSentAt, cancellationToken))
        {
            return;
        }

        var body = Compose(await reports.GetByYearAsync(cancellationToken));
        var email = scope.ServiceProvider.GetRequiredService<IEmailSender>();
        var users = await scope.ServiceProvider.GetRequiredService<IUserRepository>().GetAllAsync(cancellationToken);
        foreach (var admin in users.Where(u => u.IsActive && u.RoleName == "Admin"))
        {
            try
            {
                await email.SendAsync(admin.Email, "BCAS summary report", $"Hi {admin.FirstName},\n\n{body}", cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex, "Could not email the summary report to an Admin");
            }
        }
    }
}
