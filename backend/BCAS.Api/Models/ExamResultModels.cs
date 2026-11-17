using System.ComponentModel.DataAnnotations;

namespace BCAS.Api.Models;

/// <summary>One attempt at the entrance exam and what came of it.</summary>
public class ExamResultRecord
{
    public Guid ResultId { get; set; }
    public Guid ApplicationId { get; set; }
    public Guid UserId { get; set; }
    public int Attempt { get; set; }

    /// <summary>Passed, Failed or Retake.</summary>
    public string Result { get; set; } = string.Empty;

    public decimal? Score { get; set; }
    public string? Remarks { get; set; }
    public DateOnly? ExamDate { get; set; }
    public DateTime RecordedAt { get; set; }

    /// <summary>When Support Staff released the result to the applicant; null while it is only recorded.</summary>
    public DateTime? ReleasedAt { get; set; }
}

/// <summary>An applicant on the staff exam-results list: waiting for a result, or already given one.</summary>
public class ExamResultQueueItem
{
    /// <summary>Entrance Exam or Scholarship Exam. The list holds both; ApplicationId is that exam's own application.</summary>
    public string ExamType { get; set; } = "Entrance Exam";

    public Guid ApplicationId { get; set; }
    public Guid UserId { get; set; }
    public string ApplicantName { get; set; } = string.Empty;
    public string ApplicantEmail { get; set; } = string.Empty;
    public string? Department { get; set; }
    public string CourseAppliedFor { get; set; } = string.Empty;
    public string? YearLevel { get; set; }
    public string ApplicationStatus { get; set; } = string.Empty;
    public DateOnly? ExamDate { get; set; }

    /// <summary>The latest recorded result, or null while the result is still to be recorded.</summary>
    public string? Result { get; set; }

    public decimal? Score { get; set; }
    public string? Remarks { get; set; }
    /// <summary>Released attempts only; a score that is recorded but not yet released is not counted.</summary>
    public int Attempts { get; set; }

    public DateTime? RecordedAt { get; set; }

    /// <summary>When the latest result was released to the applicant; null while it is recorded and waiting for Support Staff.</summary>
    public DateTime? ReleasedAt { get; set; }

    /// <summary>The interview the Academic Head has already scheduled for this applicant, released together with a Passed result.</summary>
    public DateOnly? InterviewDate { get; set; }

    public TimeOnly? InterviewTime { get; set; }
    public string? InterviewLocation { get; set; }
}

/// <summary>
/// The raw score staff enter. The result is worked out from it (see ExamScoring),
/// never chosen by hand, so Admin and Support Staff always apply the same rule.
/// </summary>
public class RecordExamResultRequest
{
    [Required]
    [Range(0, 999)]
    public decimal? Score { get; set; }

    [StringLength(500)]
    public string? Remarks { get; set; }
}

/// <summary>The scoring rules the Admin has set, so staff see what a score will mean before saving it.</summary>
public class ExamScoringRulesResponse
{
    public int TotalItems { get; set; }
    public decimal PassingScore { get; set; }

    /// <summary>Retakes allowed after the first attempt; a miss beyond them is Failed.</summary>
    public int MaxRetakes { get; set; }
}

/// <summary>What the applicant's Exam Result page shows.</summary>
public class MyExamResultResponse
{
    /// <summary>Waiting, Passed, Failed or Retake: Waiting means no result has been released yet.</summary>
    public string Status { get; set; } = "Waiting";

    public decimal? Score { get; set; }
    public string? Remarks { get; set; }
    public DateTime? ReleasedAt { get; set; }
    public int Attempt { get; set; }

    /// <summary>What to do next, in plain words.</summary>
    public string NextStep { get; set; } = string.Empty;

    public string? NextStepPath { get; set; }

    /// <summary>Earlier attempts, newest first.</summary>
    public IReadOnlyList<ExamAttemptResponse> History { get; set; } = Array.Empty<ExamAttemptResponse>();
}

public class ExamAttemptResponse
{
    public int Attempt { get; set; }
    public string Result { get; set; } = string.Empty;
    public decimal? Score { get; set; }
    public DateOnly? ExamDate { get; set; }
    public DateTime RecordedAt { get; set; }
}
