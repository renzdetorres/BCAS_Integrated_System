using BCAS.Api.Data;
using BCAS.Api.Extensions;
using BCAS.Api.Models;
using BCAS.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BCAS.Api.Controllers;

/// <summary>Switching two-step sign-in on or off for one's own account.</summary>
[Authorize]
[ApiController]
[Route("api/auth/two-step")]
public class TwoStepController : ControllerBase
{
    private readonly IAccountSecurityRepository _security;
    private readonly IUserRepository _users;
    private readonly AttemptLimiter _limiter;
    private readonly IConfiguration _configuration;

    public TwoStepController(IAccountSecurityRepository security, IUserRepository users, AttemptLimiter limiter, IConfiguration configuration)
    {
        _configuration = configuration;
        _security = security;
        _users = users;
        _limiter = limiter;
    }

    [HttpGet]
    public async Task<ActionResult<TwoStepSettingResponse>> Get(CancellationToken cancellationToken) =>
        Ok(new TwoStepSettingResponse
        {
            Enabled = (await _security.GetAsync(User.GetUserId(), cancellationToken)).TwoStepEnabled,
            Required = TwoStepSignInService.IsMandatoryFor(User.IsInRole("Applicant") ? "Applicant" : string.Empty, _configuration),
        });

    [HttpPut]
    public async Task<ActionResult<TwoStepSettingResponse>> Set([FromBody] SetTwoStepRequest request, CancellationToken cancellationToken)
    {
        // The password is asked again so a computer left signed in can't be used to switch the protection off.
        var key = $"two-step-password:{User.GetUserId()}";
        var window = TimeSpan.FromMinutes(15);
        if (_limiter.Count(key, window) >= 5)
        {
            return Problem("Too many wrong passwords. Try again later.", title: "Too many attempts", statusCode: StatusCodes.Status429TooManyRequests);
        }

        var user = await _users.GetByIdAsync(User.GetUserId(), cancellationToken);
        if (user is null || !BCrypt.Net.BCrypt.Verify(request.CurrentPassword, user.PasswordHash))
        {
            _limiter.Record(key, window);
            return Problem("The current password is not correct.", title: "Not saved", statusCode: StatusCodes.Status400BadRequest);
        }

        await _security.SetTwoStepAsync(user.UserId, request.Enabled!.Value, cancellationToken);
        return Ok(new TwoStepSettingResponse { Enabled = request.Enabled.Value });
    }
}
