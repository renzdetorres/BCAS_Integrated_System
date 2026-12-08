using BCAS.Api.Extensions;
using BCAS.Api.Models;
using BCAS.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BCAS.Api.Controllers;

/// <summary>The applicant's retake and appeal requests about their entrance exam result.</summary>
[Authorize(Roles = "Applicant")]
[ApiController]
[Route("api/exam-requests")]
public class ExamRequestsController : ControllerBase
{
    private readonly IExamRequestService _service;

    public ExamRequestsController(IExamRequestService service)
    {
        _service = service;
    }

    [HttpGet]
    [ProducesResponseType(typeof(MyExamRequestsResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<MyExamRequestsResponse>> GetMine(CancellationToken cancellationToken) =>
        Ok(await _service.GetMineAsync(User.GetUserId(), cancellationToken));

    [HttpPost]
    [ProducesResponseType(typeof(MyExamRequestsResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<MyExamRequestsResponse>> Submit([FromBody] SubmitExamRequestRequest request, CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await _service.SubmitAsync(User.GetUserId(), request, cancellationToken));
        }
        catch (AdmissionStepException ex)
        {
            return Problem(ex.Message, title: "Request not sent", statusCode: StatusCodes.Status400BadRequest);
        }
    }
}

/// <summary>Where the Admin reads retake and appeal requests and decides them.</summary>
[Authorize(Roles = "Admin")]
[ApiController]
[Route("api/staff/exam-requests")]
public class StaffExamRequestsController : ControllerBase
{
    private readonly IExamRequestService _service;

    public StaffExamRequestsController(IExamRequestService service)
    {
        _service = service;
    }

    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<ExamRequestResponse>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<ExamRequestResponse>>> GetAll(CancellationToken cancellationToken) =>
        Ok(await _service.GetAllAsync(cancellationToken));

    [HttpPost("{requestId:guid}/decision")]
    [ProducesResponseType(typeof(ExamRequestResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<ExamRequestResponse>> Decide(
        Guid requestId, [FromBody] DecideExamRequestRequest request, CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await _service.DecideAsync(requestId, request, User.GetUserId(), cancellationToken));
        }
        catch (AdmissionStepException ex)
        {
            return Problem(ex.Message, title: "Request not decided", statusCode: StatusCodes.Status400BadRequest);
        }
    }
}
