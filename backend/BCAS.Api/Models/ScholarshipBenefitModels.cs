using System.ComponentModel.DataAnnotations;

namespace BCAS.Api.Models;

/// <summary>
/// One scholarship type under one level (for example Gold under Grade 7): the grades it needs and what it gives.
/// An applicant fits the highest type whose requirements their grades meet.
/// </summary>
public class ScholarshipBenefitTier
{
    public int TierId { get; set; }

    /// <summary>Grade 7, Grade 11 or First Year College.</summary>
    public string Level { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    /// <summary>What the scholar gets, in words.</summary>
    public string Benefit { get; set; } = string.Empty;

    public int TuitionPercent { get; set; }

    /// <summary>The lowest general average, in percent, that fits this type.</summary>
    public decimal MinAverage { get; set; }

    /// <summary>College only: the 1.00-scale equivalent of the average, shown for reference.</summary>
    public decimal? GradePoint { get; set; }

    /// <summary>College only: the worst single subject grade allowed (1.00 scale, a lower number is better).</summary>
    public decimal? LowestGradeAllowed { get; set; }

    public string? Conditions { get; set; }
}

public class SaveScholarshipBenefitTierRequest
{
    [Required]
    [AllowedValues("Grade 7", "Grade 11", "First Year College", ErrorMessage = "Choose Grade 7, Grade 11 or First Year College.")]
    public string? Level { get; set; }

    [Required]
    [StringLength(100)]
    public string? Name { get; set; }

    [Required]
    [StringLength(300)]
    public string? Benefit { get; set; }

    [Required]
    [Range(0, 100)]
    public int? TuitionPercent { get; set; }

    [Required]
    [Range(0, 100)]
    public decimal? MinAverage { get; set; }

    [Range(1.0, 5.0)]
    public decimal? GradePoint { get; set; }

    [Range(1.0, 5.0)]
    public decimal? LowestGradeAllowed { get; set; }

    [StringLength(500)]
    public string? Conditions { get; set; }
}
