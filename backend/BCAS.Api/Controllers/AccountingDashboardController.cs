using BCAS.Api.Models;
using BCAS.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BCAS.Api.Controllers;

/// <summary>Landing dashboard for the Accounting role: the payments waiting to be verified, rejected, and verified today.</summary>
[Authorize(Roles = "Accounting")]
[ApiController]
[Route("api/accounting/dashboard")]
public class AccountingDashboardController : ControllerBase
{
    private readonly ISupportStaffDashboardService _dashboardService;

    public AccountingDashboardController(ISupportStaffDashboardService dashboardService)
    {
        _dashboardService = dashboardService;
    }

    [HttpGet]
    [ProducesResponseType(typeof(SupportStaffDashboardResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<SupportStaffDashboardResponse>> GetDashboard(CancellationToken cancellationToken) =>
        Ok(await _dashboardService.GetDashboardAsync(cancellationToken));
}
