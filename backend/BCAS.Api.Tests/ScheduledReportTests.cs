using BCAS.Api.Models;
using BCAS.Api.Services;
using Xunit;

namespace BCAS.Api.Tests;

public class ScheduledReportTests
{
    private static readonly DateTime Now = new(2026, 12, 8, 0, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData("Off", null, false)]
    [InlineData("Weekly", null, true)]
    [InlineData("Weekly", 6, false)]
    [InlineData("Weekly", 7, true)]
    [InlineData("Monthly", 6, false)]
    [InlineData("Monthly", 8, true)]
    public void The_summary_goes_out_only_when_due(string frequency, int? daysAgo, bool due) =>
        Assert.Equal(due, ScheduledReportService.IsDue(frequency, daysAgo is null ? null : Now.AddDays(-daysAgo.Value), Now));

    [Fact]
    public void The_summary_lists_the_figures_of_each_year()
    {
        var body = ScheduledReportService.Compose(new[] { new YearComparisonRow { SchoolYear = "2026-2027", AdmissionApplications = 12 } });

        Assert.Contains("2026-2027", body);
        Assert.Contains("Admission applications: 12", body);
    }
}
