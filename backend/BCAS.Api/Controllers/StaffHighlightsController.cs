using BCAS.Api.Data;
using BCAS.Api.Extensions;
using BCAS.Api.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BCAS.Api.Controllers;

/// <summary>The "needs attention" counts at the top of each staff dashboard. Numbers only, chosen by the caller's role.</summary>
[Authorize(Roles = "Admin,Evaluator,SupportStaff,Accounting,AcademicHead")]
[ApiController]
[Route("api/staff/highlights")]
public class StaffHighlightsController : ControllerBase
{
    private readonly IHighlightsRepository _repository;

    public StaffHighlightsController(IHighlightsRepository repository)
    {
        _repository = repository;
    }

    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<DashboardHighlight>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<DashboardHighlight>>> Get(CancellationToken cancellationToken)
    {
        var role = new[] { "Admin", "Evaluator", "SupportStaff", "Accounting", "AcademicHead" }.First(User.IsInRole);
        return Ok(await _repository.GetAsync(role, User.GetUserId(), cancellationToken));
    }
}
