using BCAS.Api.Constants;
using BCAS.Api.Controllers;
using BCAS.Api.Exceptions;
using BCAS.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace BCAS.Api.Tests;

public class EvaluatorDashboardAndPaymentTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task A_payment_cannot_be_verified_without_a_sales_invoice_number(string? invoice)
    {
        // The SI check runs before anything is read or written, so no dependencies are needed to prove it.
        var service = new ExamPaymentService(null!, null!, null!, null!, null!, null!, NullLogger<ExamPaymentService>.Instance, null!);

        var error = await Assert.ThrowsAsync<ExamPaymentException>(() => service.VerifyAsync(Guid.NewGuid(), Guid.NewGuid(), invoice));

        Assert.Contains("SI", error.Message);
    }

    [Fact]
    public void The_Academic_Head_schedules_interviews_and_neither_the_Evaluator_nor_Support_Staff_do()
    {
        Assert.True(FeatureCatalog.IsKnown("AcademicHead", "/academic-head/interviews"));
        Assert.Equal("/academic-head/interviews", FeatureCatalog.FindByApiPath("AcademicHead", new PathString("/api/staff/interviews"))?.Key);
        Assert.DoesNotContain(FeatureCatalog.ByRole["Evaluator"], f => f.Key.Contains("interviews"));
        Assert.Null(FeatureCatalog.FindByApiPath("Evaluator", new PathString("/api/staff/interviews")));
        Assert.Null(FeatureCatalog.FindByApiPath("SupportStaff", new PathString("/api/staff/interviews")));
    }

    [Fact]
    public void Payments_belong_to_Accounting_and_the_Admin_not_Support_Staff()
    {
        Assert.True(FeatureCatalog.IsKnown("Accounting", "/accounting/payments"));
        Assert.Equal("/accounting/payments", FeatureCatalog.FindByApiPath("Accounting", new PathString("/api/staff/payments"))?.Key);
        Assert.Null(FeatureCatalog.FindByApiPath("SupportStaff", new PathString("/api/staff/payments")));
        Assert.Contains("Accounting", BCAS.Api.Constants.AuthConstants.AllowedStaffRoles);

        var roles = typeof(StaffPaymentsController)
            .GetCustomAttributes(typeof(AuthorizeAttribute), inherit: true)
            .Cast<AuthorizeAttribute>()
            .Select(a => a.Roles ?? string.Empty)
            .Single()
            .Split(',');
        Assert.Contains("Accounting", roles);
        Assert.Contains("Admin", roles);
        Assert.DoesNotContain("SupportStaff", roles);
    }

    [Fact]
    public void The_interview_endpoints_are_open_to_the_Academic_Head_and_Admin_but_not_the_Evaluator_or_Support_Staff()
    {
        var roles = typeof(StaffInterviewsController)
            .GetCustomAttributes(typeof(AuthorizeAttribute), inherit: true)
            .Cast<AuthorizeAttribute>()
            .Select(a => a.Roles ?? string.Empty)
            .Single()
            .Split(',');

        Assert.Contains("AcademicHead", roles);
        Assert.Contains("Admin", roles);
        Assert.DoesNotContain("Evaluator", roles);
        Assert.DoesNotContain("SupportStaff", roles);
    }

    [Fact]
    public void The_exam_permit_hint_no_longer_mentions_a_venue()
    {
        var stage = ApplicationWorkflowSteps.DescribeAdmission("ExamScheduled");

        Assert.NotNull(stage);
        Assert.DoesNotContain("venue", stage!.NextAction, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void The_Evaluator_has_its_own_scholarship_screening_page()
    {
        Assert.True(FeatureCatalog.IsKnown("Evaluator", "/evaluator/scholarship-screening"));
        Assert.Equal(
            "/evaluator/scholarship-screening",
            FeatureCatalog.FindByApiPath("Evaluator", new PathString("/api/evaluator/dashboard"))?.Key);
    }
}
