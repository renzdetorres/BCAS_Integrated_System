using System.ComponentModel.DataAnnotations;

namespace BCAS.Api.Models;

/// <summary>An applicant's request about a released entrance exam result: another attempt, or a second look at the score.</summary>
public class ExamRequestResponse
{
    public Guid RequestId { get; set; }
    public Guid ApplicationId { get; set; }
    public Guid UserId { get; set; }

    /// <summary>The exam attempt the request is about.</summary>
    public Guid ResultId { get; set; }

    /// <summary>Retake or Appeal.</summary>
    public string RequestType { get; set; } = string.Empty;

    public string Reason { get; set; } = string.Empty;

    /// <summary>Pending, Approved or Rejected.</summary>
    public string Status { get; set; } = "Pending";

    public string? DecisionNote { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? DecidedAt { get; set; }

    public string ApplicantName { get; set; } = string.Empty;
    public string ApplicantEmail { get; set; } = string.Empty;
    public string CourseAppliedFor { get; set; } = string.Empty;
    public string? Department { get; set; }
    public int Attempt { get; set; }
    public string Result { get; set; } = string.Empty;
    public decimal? Score { get; set; }
}

/// <summary>What the applicant's Exam Result page needs: what they may ask for now, and what they have asked before.</summary>
public class MyExamRequestsResponse
{
    public bool CanRequestRetake { get; set; }
    public bool CanAppeal { get; set; }

    /// <summary>The last moment (UTC) a request about the latest result is accepted.</summary>
    public DateTime? Deadline { get; set; }

    public IReadOnlyList<ExamRequestResponse> Requests { get; set; } = Array.Empty<ExamRequestResponse>();
}

public class SubmitExamRequestRequest
{
    [Required]
    [RegularExpression("^(Retake|Appeal)$", ErrorMessage = "Choose Retake or Appeal.")]
    public string? RequestType { get; set; }

    [Required]
    [StringLength(1000, MinimumLength = 10, ErrorMessage = "Explain your request in at least 10 characters.")]
    public string? Reason { get; set; }
}

public class DecideExamRequestRequest
{
    [Required]
    public bool? Approve { get; set; }

    /// <summary>Shown to the applicant. Required when rejecting.</summary>
    [StringLength(500)]
    public string? Note { get; set; }

    /// <summary>Required to approve an appeal: the score after checking the answer sheet again.</summary>
    [Range(0, 999)]
    public decimal? CorrectedScore { get; set; }
}
