using System.ComponentModel.DataAnnotations;

namespace BCAS.Api.Models;

/// <summary>One level's scholarship places. TotalSlots null means the level has no limit of its own.</summary>
public class ScholarshipLevelSlots
{
    public string Level { get; set; } = string.Empty;
    public int? TotalSlots { get; set; }
    public int Taken { get; set; }

    /// <summary>Everyone who applied at this level, whatever became of the application.</summary>
    public int Applicants { get; set; }
    public int Waiting { get; set; }
}

public class SetScholarshipLevelSlotsRequest
{
    [Required]
    [AllowedValues("Grade 7", "Grade 11", "First Year College")]
    public string? Level { get; set; }

    /// <summary>Leave empty for no limit.</summary>
    [Range(0, 10000)]
    public int? TotalSlots { get; set; }
}
