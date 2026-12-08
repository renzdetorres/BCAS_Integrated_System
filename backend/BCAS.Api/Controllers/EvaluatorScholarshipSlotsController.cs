using BCAS.Api.Extensions;
using BCAS.Api.Data;
using BCAS.Api.Models;
using BCAS.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BCAS.Api.Controllers;

/// <summary>
/// Evaluator-only, read-only view of scholarship slot counts (BISAASS-45).
/// No create/update/deactivate endpoints exist here by design - slot
/// management stays wherever an Admin-facing catalog endpoint eventually
/// lands.
/// </summary>
[Authorize(Roles = "Evaluator,Admin")]
[ApiController]
[Route("api/evaluator/scholarship-slots")]
public class EvaluatorScholarshipSlotsController : ControllerBase
{
    private readonly IEvaluatorScholarshipSlotsService _slotsService;

    public EvaluatorScholarshipSlotsController(IEvaluatorScholarshipSlotsService slotsService)
    {
        _slotsService = slotsService;
    }

    /// <summary>Evaluator-only: available/occupied slot counts for every scholarship.</summary>
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<EvaluatorScholarshipSlotsResponse>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<EvaluatorScholarshipSlotsResponse>>> GetSlots(CancellationToken cancellationToken)
    {
        var slots = await _slotsService.GetSlotsAsync(cancellationToken);
        return Ok(slots);
    }

    /// <summary>Places per level: the limit (if any), how many are taken and how many wait.</summary>
    [HttpGet("levels")]
    public async Task<ActionResult<IReadOnlyList<ScholarshipLevelSlots>>> GetLevels(
        [FromServices] IScholarshipWaitlistRepository waitlist, CancellationToken cancellationToken) =>
        Ok(await waitlist.GetLevelsAsync(cancellationToken));

    /// <summary>Admin only: sets or removes a level's limit, then fills any place that opened.</summary>
    [Authorize(Roles = "Admin")]
    [HttpPut("levels")]
    public async Task<ActionResult<IReadOnlyList<ScholarshipLevelSlots>>> SetLevel(
        [FromBody] SetScholarshipLevelSlotsRequest request,
        [FromServices] IScholarshipWaitlistRepository waitlist,
        [FromServices] IScholarshipWaitlistService waitlistService,
        CancellationToken cancellationToken)
    {
        await waitlist.SetLevelLimitAsync(request.Level!, request.TotalSlots, cancellationToken);
        await waitlistService.FillFreeSlotsAsync(User.GetUserId(), cancellationToken);
        return Ok(await waitlist.GetLevelsAsync(cancellationToken));
    }
}
