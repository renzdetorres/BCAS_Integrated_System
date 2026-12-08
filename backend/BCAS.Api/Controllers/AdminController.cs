using BCAS.Api.Data;
using BCAS.Api.Exceptions;
using BCAS.Api.Extensions;
using BCAS.Api.Models;
using BCAS.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BCAS.Api.Controllers;

[Authorize(Roles = "Admin")]
[ApiController]
[Route("api/admin")]
public class AdminController : ControllerBase
{
    private readonly IStaffProvisioningService _staffProvisioningService;
    private readonly IUserManagementService _userManagementService;
    private readonly IAuditLogService _auditLogService;

    public AdminController(
        IStaffProvisioningService staffProvisioningService,
        IUserManagementService userManagementService,
        IAuditLogService auditLogService)
    {
        _staffProvisioningService = staffProvisioningService;
        _userManagementService = userManagementService;
        _auditLogService = auditLogService;
    }

    /// <summary>
    /// Admin-only: creates a staff account (Evaluator, SupportStaff,
    /// AcademicHead, or Admin). These roles are never self-served via public
    /// registration. The created account is immediately usable for login.
    /// </summary>
    [HttpPost("staff")]
    [ProducesResponseType(typeof(UserProfileResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<UserProfileResponse>> CreateStaff(
        [FromBody] ProvisionStaffRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var response = await _staffProvisioningService.CreateStaffAsync(User.GetUserId(), request, cancellationToken);
            await _auditLogService.LogAsync(User, "StaffCreated", $"Created {response.Role} account {response.Email}{DepartmentSuffix(response)}", cancellationToken);
            return CreatedAtAction(nameof(CreateStaff), new { id = response.UserId }, response);
        }
        catch (AdminRequiredException ex)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails
            {
                Title = "Admin access required",
                Detail = ex.Message,
                Status = StatusCodes.Status403Forbidden,
            });
        }
        catch (InvalidRoleException ex)
        {
            return BadRequest(new ProblemDetails
            {
                Title = "Invalid role",
                Detail = ex.Message,
                Status = StatusCodes.Status400BadRequest,
            });
        }
        catch (InvalidDepartmentException ex)
        {
            return BadRequest(new ProblemDetails
            {
                Title = "Invalid department",
                Detail = ex.Message,
                Status = StatusCodes.Status400BadRequest,
            });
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
    }

    /// <summary>Admin-only: lists every account so one can be selected to activate/deactivate.</summary>
    [HttpGet("users")]
    [ProducesResponseType(typeof(IReadOnlyList<UserProfileResponse>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<UserProfileResponse>>> ListUsers(CancellationToken cancellationToken)
    {
        var users = await _userManagementService.ListUsersAsync(cancellationToken);
        return Ok(users);
    }

    /// <summary>
    /// Admin-only: activates or deactivates an account without deleting it.
    /// Deactivated accounts fail login (see AuthService.LoginAsync) but keep
    /// their row and any linked records untouched.
    /// </summary>
    [HttpPatch("users/{userId:guid}/status")]
    [ProducesResponseType(typeof(UserProfileResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<UserProfileResponse>> SetActiveStatus(
        Guid userId,
        [FromBody] SetActiveStatusRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var response = await _userManagementService.SetActiveStatusAsync(User.GetUserId(), userId, request.IsActive!.Value, cancellationToken);
            await _auditLogService.LogAsync(
                User,
                response.IsActive ? "UserActivated" : "UserDeactivated",
                $"{response.Email} ({response.Role})",
                cancellationToken);
            return Ok(response);
        }
        catch (AdminRequiredException ex)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails
            {
                Title = "Admin access required",
                Detail = ex.Message,
                Status = StatusCodes.Status403Forbidden,
            });
        }
        catch (InvalidAdminChangeException ex)
        {
            return BadRequest(new ProblemDetails
            {
                Title = "Admin account change not allowed",
                Detail = ex.Message,
                Status = StatusCodes.Status400BadRequest,
            });
        }
        catch (UserNotFoundException ex)
        {
            return NotFound(new ProblemDetails
            {
                Title = "Account not found",
                Detail = ex.Message,
                Status = StatusCodes.Status404NotFound,
            });
        }
    }

    /// <summary>
    /// Admin-only: edits an existing account's name, email, and role. Works
    /// across all five roles (Applicant included), unlike staff provisioning
    /// which only ever creates staff accounts.
    /// </summary>
    [HttpPut("users/{userId:guid}")]
    [ProducesResponseType(typeof(UserProfileResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<UserProfileResponse>> UpdateUser(
        Guid userId,
        [FromBody] UpdateUserRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            // An Admin changing their own address confirms it like everyone else; a typo would lock them out of the codes.
            var users = HttpContext.RequestServices.GetService<IUserRepository>();
            var before = users is null ? null : await users.GetByIdAsync(userId, cancellationToken);
            var emailChanged = before is not null && !string.Equals(before.Email, request.Email.Trim(), StringComparison.OrdinalIgnoreCase);
            if (emailChanged && userId == User.GetUserId())
            {
                try
                {
                    await HttpContext.RequestServices.GetRequiredService<IEmailChangeConfirmation>()
                        .RequireAsync(userId, request.Email, request.EmailCode, cancellationToken);
                }
                catch (EmailConfirmationRequiredException ex)
                {
                    return Problem(ex.Message, title: "Confirm your new email", statusCode: StatusCodes.Status428PreconditionRequired);
                }
                catch (DuplicateEmailException ex)
                {
                    return Problem(ex.Message, title: "Email already registered", statusCode: StatusCodes.Status409Conflict);
                }
            }

            var result = await _userManagementService.UpdateUserAsync(User.GetUserId(), userId, request, cancellationToken);
            if (emailChanged && userId != User.GetUserId())
            {
                // Someone else typed the new address, so its owner has not proved it yet.
                await HttpContext.RequestServices.GetRequiredService<IAccountSecurityRepository>().ResetEmailVerifiedAsync(userId, cancellationToken);
            }
            var response = result.User;
            // Names the account by id and records what it was before, so a swapped email or role can be traced.
            await _auditLogService.LogAsync(
                User,
                "UserUpdated",
                $"Updated {response.Email} ({response.Role}){DepartmentSuffix(response)} [account {userId}; was {result.PreviousEmail} ({result.PreviousRole})]",
                cancellationToken);
            return Ok(response);
        }
        catch (AdminRequiredException ex)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails
            {
                Title = "Admin access required",
                Detail = ex.Message,
                Status = StatusCodes.Status403Forbidden,
            });
        }
        catch (InvalidRoleException ex)
        {
            return BadRequest(new ProblemDetails
            {
                Title = "Invalid role",
                Detail = ex.Message,
                Status = StatusCodes.Status400BadRequest,
            });
        }
        catch (InvalidDepartmentException ex)
        {
            return BadRequest(new ProblemDetails
            {
                Title = "Invalid department",
                Detail = ex.Message,
                Status = StatusCodes.Status400BadRequest,
            });
        }
        catch (InvalidAdminChangeException ex)
        {
            return BadRequest(new ProblemDetails
            {
                Title = "Admin account change not allowed",
                Detail = ex.Message,
                Status = StatusCodes.Status400BadRequest,
            });
        }
        catch (UserNotFoundException ex)
        {
            return NotFound(new ProblemDetails
            {
                Title = "Account not found",
                Detail = ex.Message,
                Status = StatusCodes.Status404NotFound,
            });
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
    }

    /// <summary>
    /// Admin-only: permanently deletes an account and its
    /// records. The caller's own account, the last active Admin, and
    /// accounts that recorded decisions on other people's applications
    /// (deactivate those instead) are refused.
    /// </summary>
    [HttpDelete("users/{userId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteUser(Guid userId, CancellationToken cancellationToken)
    {
        try
        {
            var deleted = await _userManagementService.DeleteUserAsync(User.GetUserId(), userId, cancellationToken);
            await _auditLogService.LogAsync(User, "UserDeleted", $"{deleted.Email} ({deleted.Role})", cancellationToken);
            return NoContent();
        }
        catch (AdminRequiredException ex)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new ProblemDetails
            {
                Title = "Admin access required",
                Detail = ex.Message,
                Status = StatusCodes.Status403Forbidden,
            });
        }
        catch (InvalidAccountDeletionException ex)
        {
            return BadRequest(new ProblemDetails
            {
                Title = "Account can't be deleted",
                Detail = ex.Message,
                Status = StatusCodes.Status400BadRequest,
            });
        }
        catch (UserNotFoundException ex)
        {
            return NotFound(new ProblemDetails
            {
                Title = "Account not found",
                Detail = ex.Message,
                Status = StatusCodes.Status404NotFound,
            });
        }
    }

    // Department assignments decide what an Academic Head can see, so the
    // audit trail records them alongside the account change itself.
    private static string DepartmentSuffix(UserProfileResponse response) =>
        string.IsNullOrEmpty(response.Department) ? string.Empty : $", department: {response.Department}";
}
