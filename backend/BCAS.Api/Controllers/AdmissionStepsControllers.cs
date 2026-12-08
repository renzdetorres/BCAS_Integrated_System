using BCAS.Api.Exceptions;
using BCAS.Api.Extensions;
using BCAS.Api.Models;
using BCAS.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BCAS.Api.Controllers;

/// <summary>
/// Staff side of exam results, for the entrance exam and the scholarship exam alike. Support Staff encode each raw score
/// (the result follows from the score) and release it to the applicant, in one step or in two. The Admin can do the same
/// and can correct a released score; the Evaluator can see who has taken the exam and how it went, but does not encode.
/// A row's ApplicationId belongs to its exam: pass examType=Scholarship Exam for a scholarship row.
/// </summary>
[Authorize(Roles = "Admin,Evaluator,SupportStaff")]
[ApiController]
[Route("api/staff/exam-results")]
public class StaffExamResultsController : ControllerBase
{
    private readonly IExamResultService _service;
    private readonly IScholarshipExamResultService _scholarshipService;

    public StaffExamResultsController(IExamResultService service, IScholarshipExamResultService scholarshipService)
    {
        _service = service;
        _scholarshipService = scholarshipService;
    }

    private static bool IsScholarship(string? examType) => string.Equals(examType?.Trim(), Constants.ExamTypes.Scholarship, StringComparison.OrdinalIgnoreCase);

    /// <summary>Every applicant who sat an exam (entrance or scholarship) and is waiting for a result or already has one.</summary>
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<ExamResultQueueItem>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<ExamResultQueueItem>>> GetQueue(CancellationToken cancellationToken)
    {
        var entrance = await _service.GetQueueAsync(cancellationToken);
        var scholarship = await _scholarshipService.GetQueueAsync(cancellationToken);
        return Ok(entrance.Concat(scholarship).ToList());
    }

    /// <summary>The passing score and retake limit a raw score is measured against.</summary>
    [HttpGet("rules")]
    [ProducesResponseType(typeof(ExamScoringRulesResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<ExamScoringRulesResponse>> GetRules(CancellationToken cancellationToken) =>
        Ok(await _service.GetRulesAsync(cancellationToken));

    private Task<ExamResultQueueItem> RecordOne(Guid applicationId, RecordExamResultRequest request, string? examType, CancellationToken cancellationToken) =>
        IsScholarship(examType)
            ? _scholarshipService.RecordAsync(applicationId, request, User.GetUserId(), cancellationToken)
            : _service.RecordAsync(applicationId, request, User.GetUserId(), cancellationToken);

    /// <summary>
    /// Records the raw score of an applicant who has taken the exam and works out Passed, Retake or Failed. With
    /// releaseNow the applicant is told in the same step; otherwise the score waits, editable, until it is released.
    /// </summary>
    [Authorize(Roles = "Admin,SupportStaff")]
    [HttpPost("{applicationId:guid}")]
    [ProducesResponseType(typeof(ExamResultQueueItem), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ExamResultQueueItem>> Record(
        Guid applicationId, [FromBody] RecordExamResultRequest request, [FromQuery] string? examType, CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await RecordOne(applicationId, request, examType, cancellationToken));
        }
        catch (ApplicationNotFoundException ex)
        {
            return Problem(ex.Message, title: "Application not found", statusCode: StatusCodes.Status404NotFound);
        }
        catch (Exception ex) when (ex is AdmissionStepException or InvalidStatusTransitionException or StatusPreconditionNotMetException)
        {
            return Problem(ex.Message, title: "Result not recorded", statusCode: StatusCodes.Status400BadRequest);
        }
    }

    /// <summary>Releases a recorded result to the applicant and moves the application on: a pass to the interview, a retake back to choosing a schedule, a fail to a closed application.</summary>
    [Authorize(Roles = "Admin,SupportStaff")]
    [HttpPost("{applicationId:guid}/release")]
    [ProducesResponseType(typeof(ExamResultQueueItem), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ExamResultQueueItem>> Release(Guid applicationId, [FromQuery] string? examType, CancellationToken cancellationToken)
    {
        try
        {
            return Ok(IsScholarship(examType)
                ? await _scholarshipService.ReleaseAsync(applicationId, User.GetUserId(), cancellationToken)
                : await _service.ReleaseAsync(applicationId, User.GetUserId(), cancellationToken));
        }
        catch (ApplicationNotFoundException ex)
        {
            return Problem(ex.Message, title: "Application not found", statusCode: StatusCodes.Status404NotFound);
        }
        catch (Exception ex) when (ex is AdmissionStepException or InvalidStatusTransitionException or StatusPreconditionNotMetException)
        {
            return Problem(ex.Message, title: "Result not released", statusCode: StatusCodes.Status400BadRequest);
        }
    }

    /// <summary>
    /// Encodes many scores at once (bulk entry). Each row is saved on its own and reports its own outcome, so one wrong row
    /// does not stop the others. releaseNow applies to every row that is saved.
    /// </summary>
    [Authorize(Roles = "Admin,SupportStaff")]
    [HttpPost("bulk")]
    [ProducesResponseType(typeof(IReadOnlyList<BulkExamScoreOutcome>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<IReadOnlyList<BulkExamScoreOutcome>>> RecordBulk(
        [FromBody] BulkRecordExamResultRequest request, [FromQuery] bool releaseNow, CancellationToken cancellationToken)
    {
        var outcomes = new List<BulkExamScoreOutcome>();
        foreach (var entry in request.Entries)
        {
            var outcome = new BulkExamScoreOutcome { ApplicationId = entry.ApplicationId };
            try
            {
                outcome.Item = await RecordOne(
                    entry.ApplicationId,
                    new RecordExamResultRequest { Score = entry.Score, Remarks = entry.Remarks, ReleaseNow = releaseNow },
                    entry.ExamType,
                    cancellationToken);
                outcome.Saved = true;
            }
            catch (ApplicationNotFoundException ex)
            {
                outcome.Error = ex.Message;
            }
            catch (Exception ex) when (ex is AdmissionStepException or InvalidStatusTransitionException or StatusPreconditionNotMetException)
            {
                outcome.Error = ex.Message;
            }

            outcomes.Add(outcome);
        }

        return Ok(outcomes);
    }

    /// <summary>Corrects a score after it was released. A reason is required, and the corrected score must lead to the same result.</summary>
    [Authorize(Roles = "Admin,SupportStaff")]
    [HttpPost("{applicationId:guid}/correct")]
    [ProducesResponseType(typeof(ExamResultQueueItem), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ExamResultQueueItem>> Correct(
        Guid applicationId, [FromBody] CorrectExamResultRequest request, [FromQuery] string? examType, CancellationToken cancellationToken)
    {
        try
        {
            return Ok(IsScholarship(examType)
                ? await _scholarshipService.CorrectAsync(applicationId, request, User.GetUserId(), cancellationToken)
                : await _service.CorrectAsync(applicationId, request, User.GetUserId(), cancellationToken));
        }
        catch (ApplicationNotFoundException ex)
        {
            return Problem(ex.Message, title: "Application not found", statusCode: StatusCodes.Status404NotFound);
        }
        catch (Exception ex) when (ex is AdmissionStepException or InvalidStatusTransitionException or StatusPreconditionNotMetException)
        {
            return Problem(ex.Message, title: "Score not corrected", statusCode: StatusCodes.Status400BadRequest);
        }
    }

    /// <summary>What has happened to one applicant's score: recorded, corrected, released, with who and when. Everyone with this page can read it.</summary>
    [HttpGet("{applicationId:guid}/history")]
    [ProducesResponseType(typeof(IReadOnlyList<ExamScoreChangeResponse>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<ExamScoreChangeResponse>>> GetHistory(
        Guid applicationId, [FromQuery] string? examType, CancellationToken cancellationToken) =>
        Ok(IsScholarship(examType)
            ? await _scholarshipService.GetHistoryAsync(applicationId, cancellationToken)
            : await _service.GetHistoryAsync(applicationId, cancellationToken));
}

/// <summary>
/// Staff side of interviews and the admission result they decide. The Academic Head schedules the interview of the
/// applicants who passed in their own department and says who is ready for enrollment; the Admin can do it for any department.
/// </summary>
[Authorize(Roles = "Admin,AcademicHead")]
[ApiController]
[Route("api/staff/interviews")]
public class StaffInterviewsController : ControllerBase
{
    private readonly IInterviewService _service;
    private readonly IAcademicHeadScopeService _scopeService;

    public StaffInterviewsController(IInterviewService service, IAcademicHeadScopeService scopeService)
    {
        _service = service;
        _scopeService = scopeService;
    }

    private ObjectResult DepartmentNotAssigned(AcademicHeadDepartmentNotAssignedException ex) =>
        Problem(ex.Message, title: "No department assigned", statusCode: StatusCodes.Status403Forbidden);

    /// <summary>For an Academic Head: refuses an applicant outside their department with the same answer as a missing one.</summary>
    private async Task EnsureInScopeAsync(Guid applicationId, CancellationToken cancellationToken)
    {
        if (!User.IsInRole("AcademicHead")) return;

        var department = await _scopeService.GetAssignedDepartmentAsync(User.GetUserId(), cancellationToken);
        var item = await _service.GetQueueItemAsync(applicationId, cancellationToken);
        if (item is null || !string.Equals(item.Department, department, StringComparison.Ordinal))
        {
            throw new ApplicationNotFoundException(applicationId);
        }
    }

    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<InterviewQueueItemResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<IReadOnlyList<InterviewQueueItemResponse>>> GetQueue(CancellationToken cancellationToken)
    {
        try
        {
            var queue = await _service.GetQueueAsync(cancellationToken);
            if (User.IsInRole("AcademicHead"))
            {
                var department = await _scopeService.GetAssignedDepartmentAsync(User.GetUserId(), cancellationToken);
                queue = queue.Where(item => string.Equals(item.Department, department, StringComparison.Ordinal)).ToList();
            }

            return Ok(queue);
        }
        catch (AcademicHeadDepartmentNotAssignedException ex)
        {
            return DepartmentNotAssigned(ex);
        }
    }

    [HttpPut("{applicationId:guid}")]
    [ProducesResponseType(typeof(InterviewQueueItemResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<InterviewQueueItemResponse>> Schedule(Guid applicationId, [FromBody] ScheduleInterviewRequest request, CancellationToken cancellationToken)
    {
        try
        {
            await EnsureInScopeAsync(applicationId, cancellationToken);
            return Ok(await _service.ScheduleAsync(applicationId, request, User.GetUserId(), cancellationToken));
        }
        catch (AcademicHeadDepartmentNotAssignedException ex)
        {
            return DepartmentNotAssigned(ex);
        }
        catch (ApplicationNotFoundException ex)
        {
            return Problem(ex.Message, title: "Application not found", statusCode: StatusCodes.Status404NotFound);
        }
        catch (AdmissionStepException ex)
        {
            return Problem(ex.Message, title: "Interview not scheduled", statusCode: StatusCodes.Status400BadRequest);
        }
    }

    [HttpPost("{applicationId:guid}/evaluate")]
    [ProducesResponseType(typeof(InterviewQueueItemResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<InterviewQueueItemResponse>> Evaluate(Guid applicationId, [FromBody] EvaluateInterviewRequest request, CancellationToken cancellationToken)
    {
        try
        {
            await EnsureInScopeAsync(applicationId, cancellationToken);
            return Ok(await _service.EvaluateAsync(applicationId, request, User.GetUserId(), cancellationToken));
        }
        catch (AcademicHeadDepartmentNotAssignedException ex)
        {
            return DepartmentNotAssigned(ex);
        }
        catch (ApplicationNotFoundException ex)
        {
            return Problem(ex.Message, title: "Application not found", statusCode: StatusCodes.Status404NotFound);
        }
        catch (Exception ex) when (ex is AdmissionStepException or InvalidStatusTransitionException or StatusPreconditionNotMetException)
        {
            return Problem(ex.Message, title: "Result not recorded", statusCode: StatusCodes.Status400BadRequest);
        }
    }
}

/// <summary>The applicant's own exam result.</summary>
[Authorize(Roles = "Applicant")]
[ApiController]
[Route("api/exam-result")]
public class ExamResultController : ControllerBase
{
    private readonly IExamResultService _service;

    public ExamResultController(IExamResultService service)
    {
        _service = service;
    }

    [HttpGet]
    [ProducesResponseType(typeof(MyExamResultResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<MyExamResultResponse>> Get(CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await _service.GetMyResultAsync(User.GetUserId(), cancellationToken));
        }
        catch (NoAdmissionApplicationException ex)
        {
            return Problem(ex.Message, title: "No admission application", statusCode: StatusCodes.Status400BadRequest);
        }
    }
}

/// <summary>The applicant's own interview schedule and admission outcome.</summary>
[Authorize(Roles = "Applicant")]
[ApiController]
[Route("api/interview")]
public class InterviewController : ControllerBase
{
    private readonly IInterviewService _service;

    public InterviewController(IInterviewService service)
    {
        _service = service;
    }

    [HttpGet]
    [ProducesResponseType(typeof(MyInterviewResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<MyInterviewResponse>> Get(CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await _service.GetMyInterviewAsync(User.GetUserId(), cancellationToken));
        }
        catch (NoAdmissionApplicationException ex)
        {
            return Problem(ex.Message, title: "No admission application", statusCode: StatusCodes.Status400BadRequest);
        }
    }
}
