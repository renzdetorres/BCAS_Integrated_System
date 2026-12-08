using System.ComponentModel.DataAnnotations;
using BCAS.Api.Constants;

namespace BCAS.Api.Models;

public class SubmitScholarshipApplicationRequest : IValidatableObject
{
    [Required]
    public int? ScholarshipId { get; set; }

    /// <summary>The general average in percent.</summary>
    [Required]
    [Range(0, 100, ErrorMessage = "Enter your general average in percent, from 0 to 100.")]
    public decimal? GradeAverage { get; set; }

    /// <summary>First Year College only: the lowest single subject grade, on the 1.00 scale.</summary>
    [Range(1.0, 5.0, ErrorMessage = "The lowest grade is on the 1.00 to 5.00 scale.")]
    public decimal? LowestGrade { get; set; }

    /// <summary>Grade 7, Grade 11 or First Year College.</summary>
    [Required]
    [AllowedValues("Grade 7", "Grade 11", "First Year College")]
    public string? LevelApplied { get; set; }

    [Required]
    [StringLength(200, MinimumLength = 1)]
    public string? ApplicantFullName { get; set; }

    [Required]
    [StringLength(200, MinimumLength = 1)]
    public string? SchoolLastAttended { get; set; }

    /// <summary>Parent or Official guardian.</summary>
    [Required]
    [AllowedValues("Parent", "Official guardian")]
    public string? GuardianRole { get; set; }

    [Required]
    [StringLength(200, MinimumLength = 1)]
    public string? GuardianName { get; set; }

    [Required]
    [RegularExpression(PhilippinePhone.Pattern, ErrorMessage = PhilippinePhone.ErrorMessage)]
    public string? GuardianContact { get; set; }

    [Required]
    [EmailAddress]
    [StringLength(256)]
    public string? GuardianEmail { get; set; }

    [Required]
    public bool? ConsentTerms { get; set; }

    [Required]
    public bool? ConsentParticipation { get; set; }

    [Required]
    public bool? ConsentCertification { get; set; }

    /// <summary>Grade 7 and Grade 11: the quarter the general average is from, or "Final rating".</summary>
    [StringLength(40)]
    public string? GradePeriod { get; set; }

    [SignatureImage]
    public string? ApplicantSignatureImage { get; set; }

    [SignatureImage]
    public string? GuardianSignatureImage { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (LevelApplied == "First Year College" && LowestGrade is null)
        {
            yield return new ValidationResult("Enter your lowest subject grade (1.00 to 5.00).", new[] { nameof(LowestGrade) });
        }

        if (LevelApplied is "Grade 7" or "Grade 11" && !GradePeriods.Allowed.Contains(GradePeriod ?? string.Empty))
        {
            yield return new ValidationResult("Choose which quarter your general average is from.", new[] { nameof(GradePeriod) });
        }
    }
}
