using BCAS.Api.Data;
using BCAS.Api.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BCAS.Api.Controllers;

/// <summary>The scholarship benefit table, read by applicants and staff alike.</summary>
[Authorize]
[ApiController]
[Route("api/scholarship-benefits")]
public class ScholarshipBenefitsController : ControllerBase
{
    private readonly IScholarshipBenefitRepository _repository;

    public ScholarshipBenefitsController(IScholarshipBenefitRepository repository)
    {
        _repository = repository;
    }

    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<ScholarshipBenefitTier>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<ScholarshipBenefitTier>>> GetAll(CancellationToken cancellationToken) =>
        Ok(await _repository.GetAllAsync(cancellationToken));
}

/// <summary>Where the Admin keeps the benefit table up to date. Every change returns the whole table.</summary>
[Authorize(Roles = "Admin")]
[ApiController]
[Route("api/admin/scholarship-benefits")]
public class AdminScholarshipBenefitsController : ControllerBase
{
    private readonly IScholarshipBenefitRepository _repository;

    public AdminScholarshipBenefitsController(IScholarshipBenefitRepository repository)
    {
        _repository = repository;
    }

    [HttpPost]
    public Task<ActionResult<IReadOnlyList<ScholarshipBenefitTier>>> Add(
        [FromBody] SaveScholarshipBenefitTierRequest request, CancellationToken cancellationToken) => Save(null, request, cancellationToken);

    [HttpPut("{tierId:int}")]
    public Task<ActionResult<IReadOnlyList<ScholarshipBenefitTier>>> Update(
        int tierId, [FromBody] SaveScholarshipBenefitTierRequest request, CancellationToken cancellationToken) => Save(tierId, request, cancellationToken);

    [HttpDelete("{tierId:int}")]
    public async Task<ActionResult<IReadOnlyList<ScholarshipBenefitTier>>> Delete(int tierId, CancellationToken cancellationToken)
    {
        if (!await _repository.DeleteAsync(tierId, cancellationToken))
        {
            return Problem("That scholarship type no longer exists.", title: "Not found", statusCode: StatusCodes.Status404NotFound);
        }

        return Ok(await _repository.GetAllAsync(cancellationToken));
    }

    private async Task<ActionResult<IReadOnlyList<ScholarshipBenefitTier>>> Save(
        int? tierId, SaveScholarshipBenefitTierRequest request, CancellationToken cancellationToken)
    {
        if (!await _repository.SaveAsync(tierId, request, cancellationToken))
        {
            return Problem(
                "This level already has a scholarship type with that name, or the row was removed.",
                title: "Not saved", statusCode: StatusCodes.Status409Conflict);
        }

        return Ok(await _repository.GetAllAsync(cancellationToken));
    }
}
