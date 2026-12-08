using BCAS.Api.Constants;
using BCAS.Api.Controllers;
using BCAS.Api.Models;
using BCAS.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace BCAS.Api.Tests;

/// <summary>Retake and appeal requests: who may ask, until when, and who decides.</summary>
public class ExamRequestRulesTests
{
    private static readonly DateTime Now = new(2026, 12, 10, 8, 0, 0, DateTimeKind.Utc);

    private static ExamResultRecord Released(string result, int daysAgo = 1) =>
        new() { ResultId = Guid.NewGuid(), Attempt = 1, Result = result, ReleasedAt = Now.AddDays(-daysAgo) };

    [Fact]
    public void A_failed_applicant_may_ask_for_a_retake_or_appeal()
    {
        var eligibility = ExamRequestRules.Check(Released("Failed"), "Rejected", alreadyRequested: false, Now);

        Assert.True(eligibility.CanRequestRetake);
        Assert.True(eligibility.CanAppeal);
    }

    [Theory]
    [InlineData("DocumentsCleared")]
    [InlineData("ExamScheduled")]
    public void A_retake_result_can_only_be_appealed_because_they_can_already_book_again(string status)
    {
        var eligibility = ExamRequestRules.Check(Released("Retake"), status, alreadyRequested: false, Now);

        Assert.False(eligibility.CanRequestRetake);
        Assert.True(eligibility.CanAppeal);
    }

    [Theory]
    [InlineData("Passed", "Registration", 1, false)]
    [InlineData("Failed", "Rejected", 8, false)]
    [InlineData("Failed", "Rejected", 1, true)]
    [InlineData("Failed", "DocumentsCleared", 1, false)]
    [InlineData("Retake", "ExamDone", 1, false)]
    public void Nothing_is_open_after_a_pass_after_seven_days_after_one_request_or_once_things_moved_on(
        string result, string status, int daysAgo, bool alreadyRequested)
    {
        var eligibility = ExamRequestRules.Check(Released(result, daysAgo), status, alreadyRequested, Now);

        Assert.False(eligibility.CanRequestRetake);
        Assert.False(eligibility.CanAppeal);
    }

    [Fact]
    public void An_unreleased_score_cannot_be_asked_about()
    {
        var eligibility = ExamRequestRules.Check(new ExamResultRecord { Result = "Failed" }, "ExamDone", false, Now);

        Assert.False(eligibility.CanAppeal);
        Assert.Null(eligibility.Deadline);
    }

    [Fact]
    public void Only_the_Admin_decides_requests_and_only_applicants_send_them()
    {
        static string? Roles(Type type) => type.GetCustomAttributes(typeof(AuthorizeAttribute), true).Cast<AuthorizeAttribute>().Single().Roles;

        Assert.Equal("Admin", Roles(typeof(StaffExamRequestsController)));
        Assert.Equal("Applicant", Roles(typeof(ExamRequestsController)));
        Assert.Equal("/admin/exam-requests", FeatureCatalog.FindByApiPath("Admin", new PathString("/api/staff/exam-requests"))?.Key);
        Assert.Equal("/exam-result", FeatureCatalog.FindByApiPath("Applicant", new PathString("/api/exam-requests"))?.Key);
    }
}
