using BCAS.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BCAS.Api.Controllers;

/// <summary>What is still missing from the host's settings, for the Admin.</summary>
[Authorize(Roles = "Admin")]
[ApiController]
[Route("api/admin/setup-check")]
public class AdminSetupCheckController : ControllerBase
{
    [HttpGet]
    public ActionResult<IReadOnlyList<string>> Get([FromServices] IConfiguration configuration, [FromServices] IHostEnvironment environment) =>
        Ok(ConfigurationCheck.Problems(configuration, environment.IsDevelopment()));
}
