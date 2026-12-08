using BCAS.Api.Constants;
using BCAS.Api.Data;
using BCAS.Api.Exceptions;
using BCAS.Api.Mapping;
using BCAS.Api.Models;

namespace BCAS.Api.Services;

public class UserManagementService : IUserManagementService
{
    private readonly IUserRepository _userRepository;
    private readonly IAdminGuard _adminGuard;
    private readonly IAuthService _authService;
    private readonly ILogger<UserManagementService> _logger;

    public UserManagementService(IUserRepository userRepository, IAdminGuard adminGuard, IAuthService authService, ILogger<UserManagementService> logger)
    {
        _userRepository = userRepository;
        _adminGuard = adminGuard;
        _authService = authService;
        _logger = logger;
    }

    public async Task<IReadOnlyList<UserProfileResponse>> ListUsersAsync(CancellationToken cancellationToken = default)
    {
        var users = await _userRepository.GetAllAsync(cancellationToken);
        return users.Select(u => u.ToProfileResponse()).ToList();
    }

    public async Task<UserProfileResponse> SetActiveStatusAsync(Guid callerUserId, Guid userId, bool isActive, CancellationToken cancellationToken = default)
    {
        // Switching another Admin's account on or off is as powerful as editing it, so only an active Admin may do it.
        var current = await _userRepository.GetByIdAsync(userId, cancellationToken) ?? throw new UserNotFoundException(userId);
        if (current.RoleName == "Admin" && callerUserId != userId)
        {
            await _adminGuard.EnsureAsync(callerUserId, "activate or deactivate another Admin account", cancellationToken);
        }

        if (!isActive)
        {
            await EnsureNotLastAdminAsync(userId, "deactivate", cancellationToken);
        }

        var user = await _userRepository.SetActiveStatusAsync(userId, isActive, cancellationToken)
            ?? throw new UserNotFoundException(userId);

        _logger.LogInformation("Account {Email} set to IsActive={IsActive}", user.Email, user.IsActive);

        return user.ToProfileResponse();
    }

    public async Task<UserUpdateResult> UpdateUserAsync(Guid callerUserId, Guid userId, UpdateUserRequest request, CancellationToken cancellationToken = default)
    {
        if (!AuthConstants.AllRoles.Contains(request.Role))
        {
            throw new InvalidRoleException(request.Role, AuthConstants.AllRoles);
        }

        var target = await _userRepository.GetByIdAsync(userId, cancellationToken) ?? throw new UserNotFoundException(userId);
        var normalizedEmail = request.Email.Trim().ToLowerInvariant();

        // Changing an Admin's email would let the editor take the account over through "Forgot password", and making
        // someone an Admin hands out Admin access, so both are checked against the caller's own Admin account. An Admin may still fix their own
        // name or department without them (their email and role stay as they are).
        if (target.RoleName == "Admin" || request.Role == "Admin")
        {
            var onlyOwnHarmlessEdit = callerUserId == userId
                && string.Equals(target.Email, normalizedEmail, StringComparison.OrdinalIgnoreCase)
                && request.Role == target.RoleName;
            if (!onlyOwnHarmlessEdit)
            {
                await _adminGuard.EnsureAsync(callerUserId, "change an Admin account's email or role, or make someone an Admin", cancellationToken);
            }
        }

        if (request.Role != "Admin")
        {
            await EnsureNotLastAdminAsync(userId, "move to another role", cancellationToken);
        }

        var user = await _userRepository.UpdateAsync(
            userId,
            request.FirstName.Trim(),
            request.LastName.Trim(),
            normalizedEmail,
            request.Role,
            DepartmentRules.ForRole(request.Role, request.Department),
            cancellationToken) ?? throw new UserNotFoundException(userId);

        _logger.LogInformation(
            "Account {UserId} updated by {CallerUserId}: Email {OldEmail} -> {Email}, Role {OldRole} -> {Role}",
            user.UserId, callerUserId, target.Email, user.Email, target.RoleName, user.RoleName);

        // The old address hears about it, since "Forgot password" goes to the new one from now on.
        if (!string.Equals(target.Email, user.Email, StringComparison.OrdinalIgnoreCase))
        {
            _authService.NotifyEmailChanged(target.Email, target.FirstName, user.Email);
        }

        return new UserUpdateResult(user.ToProfileResponse(), target.Email, target.RoleName);
    }

    public async Task<UserProfileResponse> DeleteUserAsync(Guid callerUserId, Guid userId, CancellationToken cancellationToken = default)
    {
        await _adminGuard.EnsureAsync(callerUserId, "delete accounts", cancellationToken);

        if (callerUserId == userId)
        {
            throw new InvalidAccountDeletionException("You can't delete your own account.");
        }

        var target = await _userRepository.GetByIdAsync(userId, cancellationToken) ?? throw new UserNotFoundException(userId);

        try
        {
            await EnsureNotLastAdminAsync(userId, "delete", cancellationToken);
        }
        catch (InvalidAdminChangeException ex)
        {
            throw new InvalidAccountDeletionException(ex.Message);
        }

        var outcome = await _userRepository.DeleteAccountAsync(userId, cancellationToken);
        if (outcome == AccountDeleteOutcome.NotFound) throw new UserNotFoundException(userId);
        if (outcome == AccountDeleteOutcome.HasRecordedActivity)
        {
            throw new InvalidAccountDeletionException(
                "This account has recorded decisions, screenings, reservations or replies on other people's applications, so it can't be deleted. Deactivate it instead.");
        }

        _logger.LogInformation("Account {Email} deleted by {CallerUserId}", target.Email, callerUserId);
        return target.ToProfileResponse();
    }

    /// <summary>
    /// Only an Admin can manage accounts and settings, so the last active
    /// Admin can't be removed from that position by any route - deactivate,
    /// delete or role change.
    /// </summary>
    private async Task EnsureNotLastAdminAsync(Guid userId, string action, CancellationToken cancellationToken)
    {
        var target = await _userRepository.GetByIdAsync(userId, cancellationToken);
        if (target is not { IsActive: true, RoleName: "Admin" }) return;

        if (await _userRepository.CountActiveAdminsAsync(cancellationToken) <= 1)
        {
            throw new InvalidAdminChangeException(
                $"You can't {action} the only active Admin. Make another account an Admin first.");
        }
    }

    private static string? NullIfEmpty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
