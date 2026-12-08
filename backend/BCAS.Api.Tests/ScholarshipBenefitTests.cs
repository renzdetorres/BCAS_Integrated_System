using System.ComponentModel.DataAnnotations;
using BCAS.Api.Constants;
using BCAS.Api.Controllers;
using BCAS.Api.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace BCAS.Api.Tests;

/// <summary>The benefit table and the grades an applicant gives against it.</summary>
public class ScholarshipBenefitTests
{
    private static List<string> Errors(object model)
    {
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(model, new ValidationContext(model), results, validateAllProperties: true);
        return results.SelectMany(r => r.MemberNames).ToList();
    }

    private static SubmitScholarshipApplicationRequest Application(string level, decimal average, decimal? lowest = null) => new()
    {
        ScholarshipId = 1, LevelApplied = level, GradeAverage = average, LowestGrade = lowest,
        GradePeriod = level == "First Year College" ? null : "1st Quarter",
        ApplicantFullName = "Test Applicant", SchoolLastAttended = "Test School", GuardianRole = "Parent",
        GuardianName = "Test Guardian", GuardianContact = "+639171234567", GuardianEmail = "guardian@example.com",
        ConsentTerms = true, ConsentParticipation = true, ConsentCertification = true,
    };

    [Fact]
    public void College_applicants_must_give_their_lowest_grade_on_the_one_point_scale()
    {
        Assert.Contains("LowestGrade", Errors(Application("First Year College", 94)));
        Assert.Contains("LowestGrade", Errors(Application("First Year College", 94, 89)));
        Assert.Empty(Errors(Application("First Year College", 94, 2.00m)));
    }

    [Fact]
    public void Grade_7_needs_only_the_average_which_is_a_percentage()
    {
        Assert.Empty(Errors(Application("Grade 7", 97)));
        Assert.Contains("GradeAverage", Errors(Application("Grade 7", 101)));
    }

    [Fact]
    public void Only_the_Admin_changes_the_benefit_table()
    {
        var attribute = (AuthorizeAttribute)typeof(AdminScholarshipBenefitsController).GetCustomAttributes(typeof(AuthorizeAttribute), true).Single();

        Assert.Equal("Admin", attribute.Roles);
        Assert.Equal("/admin/scholarships", FeatureCatalog.FindByApiPath("Admin", new PathString("/api/admin/scholarship-benefits"))?.Key);
    }
}
