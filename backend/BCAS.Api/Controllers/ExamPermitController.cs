using BCAS.Api.Data;
using BCAS.Api.Exceptions;
using BCAS.Api.Extensions;
using BCAS.Api.Models;
using BCAS.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BCAS.Api.Controllers;

[Authorize(Roles = "Applicant")]
[ApiController]
[Route("api/exam-permit")]
public class ExamPermitController : ControllerBase
{
    private readonly IExamPermitService _examPermitService;
    private readonly IApplicantDocumentRepository _documentRepository;

    public ExamPermitController(IExamPermitService examPermitService, IApplicantDocumentRepository documentRepository)
    {
        _examPermitService = examPermitService;
        _documentRepository = documentRepository;
    }

    /// <summary>The applicant's own 2x2 ID picture, printed on their exam permit.</summary>
    [HttpGet("photo")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetMyPhoto(CancellationToken cancellationToken)
    {
        var file = await _documentRepository.GetFileAsync(User.GetUserId(), Constants.DocumentConstants.IdPicture, cancellationToken);
        return file is null ? NotFound() : ExamPaymentController.ServeInline(this, file);
    }

    /// <summary>The signed-in applicant's exam permit - schedule and permit number.</summary>
    [HttpGet]
    [ProducesResponseType(typeof(ExamPermitResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<ExamPermitResponse>> GetMyPermit(CancellationToken cancellationToken)
    {
        try
        {
            var permit = await _examPermitService.GetMyPermitAsync(User.GetUserId(), cancellationToken);
            return Ok(permit);
        }
        catch (NoExamScheduleSelectedException ex)
        {
            return BadRequest(new ProblemDetails
            {
                Title = "No exam schedule selected",
                Detail = ex.Message,
                Status = StatusCodes.Status400BadRequest,
            });
        }
        catch (PermitNotReleasedException ex)
        {
            return BadRequest(new ProblemDetails
            {
                Title = "Permit not released",
                Detail = ex.Message,
                Status = StatusCodes.Status400BadRequest,
            });
        }
    }

    /// <summary>The signed-in applicant's most recently submitted reschedule request, if any.</summary>
    [HttpGet("reschedule-request")]
    [ProducesResponseType(typeof(ExamRescheduleRequestResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<ActionResult<ExamRescheduleRequestResponse>> GetMyRescheduleRequest(CancellationToken cancellationToken)
    {
        var request = await _examPermitService.GetMyRescheduleRequestAsync(User.GetUserId(), cancellationToken);
        // 204 rather than 404: no request yet is a normal state, not an error in the browser console.
        return request is null ? NoContent() : Ok(request);
    }

    /// <summary>
    /// Submits a request to reschedule off the applicant's currently
    /// confirmed exam. Blocked while a previous request is still Pending.
    /// </summary>
    [HttpPost("reschedule-request")]
    [ProducesResponseType(typeof(ExamRescheduleRequestResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<ExamRescheduleRequestResponse>> SubmitRescheduleRequest(
        [FromBody] SubmitExamRescheduleRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var response = await _examPermitService.SubmitRescheduleRequestAsync(User.GetUserId(), request, cancellationToken);
            return CreatedAtAction(nameof(GetMyRescheduleRequest), response);
        }
        catch (NoExamScheduleSelectedException ex)
        {
            return BadRequest(new ProblemDetails
            {
                Title = "No exam schedule selected",
                Detail = ex.Message,
                Status = StatusCodes.Status400BadRequest,
            });
        }
        catch (RescheduleRequestAlreadyPendingException ex)
        {
            return BadRequest(new ProblemDetails
            {
                Title = "Reschedule request already pending",
                Detail = ex.Message,
                Status = StatusCodes.Status400BadRequest,
            });
        }
    }
}
