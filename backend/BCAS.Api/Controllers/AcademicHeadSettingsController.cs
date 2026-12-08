using BCAS.Api.Exceptions;
using BCAS.Api.Extensions;
using BCAS.Api.Models;
using BCAS.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BCAS.Api.Controllers;

/// <summary>Academic Head-facing self-service settings (BISAASS-50): own profile details and password.</summary>
[Authorize(Roles = "AcademicHead")]
[ApiController]
[Route("api/academic-head/settings")]
public class AcademicHeadSettingsController : ControllerBase
{
    private readonly IAcademicHeadSettingsService _settingsService;

    public AcademicHeadSettingsController(IAcademicHeadSettingsService settingsService)
    {
        _settingsService = settingsService;
    }

    /// <summary>Returns the signed-in Academic Head's own account details.</summary>
    [HttpGet]
    [ProducesResponseType(typeof(UserProfileResponse), StatusCodes.Status200OK)]
    public async Task<ActionResult<UserProfileResponse>> GetMyProfile(CancellationToken cancellationToken)
    {
        var profile = await _settingsService.GetMyProfileAsync(User.GetUserId(), cancellationToken);
        return Ok(profile);
    }

    /// <summary>
    /// Updates the signed-in Academic Head's own name and email. Role,
    /// Department, and active status are never editable here - only an
    /// Admin can change those.
    /// </summary>
    [HttpPut("profile")]
    [ProducesResponseType(typeof(UserProfileResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<UserProfileResponse>> UpdateMyProfile(
        [FromBody] UpdateMyProfileRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var profile = await _settingsService.UpdateMyProfileAsync(User.GetUserId(), request, cancellationToken);
            return Ok(profile);
        }
        catch (EmailConfirmationRequiredException ex)
        {
            return Problem(ex.Message, title: "Confirm your new email", statusCode: StatusCodes.Status428PreconditionRequired);
        }
        catch (DuplicateEmailException ex)
        {
            return Conflict(new ProblemDetails
            {
                Title = "Email already registered",
                Detail = ex.Message,
                Status = StatusCodes.Status409Conflict,
            });
        }
        catch (IncorrectCurrentPasswordException ex)
        {
            return BadRequest(new ProblemDetails
            {
                Title = "Incorrect current password",
                Detail = ex.Message,
                Status = StatusCodes.Status400BadRequest,
            });
        }
        catch (TooManyPasswordAttemptsException ex)
        {
            return this.TooManyAttempts(ex.RetryAfterSeconds);
        }
    }

    /// <summary>
    /// Changes the signed-in Academic Head's own password. Requires the
    /// current password. Signs out every other session and refreshes this one's
    /// cookie so the caller stays signed in (same as
    /// ApplicantController.ChangePassword).
    /// </summary>
    [HttpPut("password")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ChangeMyPassword(
        [FromBody] ChangePasswordRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var session = await _settingsService.ChangeMyPasswordAsync(User.GetUserId(), request, cancellationToken);
            this.SetAuthCookie(session.Token, session.ExpiresAtUtc);
            return NoContent();
        }
        catch (IncorrectCurrentPasswordException ex)
        {
            return BadRequest(new ProblemDetails
            {
                Title = "Incorrect current password",
                Detail = ex.Message,
                Status = StatusCodes.Status400BadRequest,
            });
        }
        catch (NewPasswordSameAsCurrentException ex)
        {
            return BadRequest(new ProblemDetails
            {
                Title = "Choose a different password",
                Detail = ex.Message,
                Status = StatusCodes.Status400BadRequest,
            });
        }
        catch (TooManyPasswordAttemptsException ex)
        {
            return this.TooManyAttempts(ex.RetryAfterSeconds);
        }
    }
}
