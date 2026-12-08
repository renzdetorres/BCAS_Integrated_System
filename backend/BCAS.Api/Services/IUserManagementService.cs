using BCAS.Api.Models;

namespace BCAS.Api.Services;

public interface IUserManagementService
{
    Task<IReadOnlyList<UserProfileResponse>> ListUsersAsync(CancellationToken cancellationToken = default);

    Task<UserProfileResponse> SetActiveStatusAsync(Guid callerUserId, Guid userId, bool isActive, CancellationToken cancellationToken = default);

    /// <summary>
    /// Edits an existing account's name, email, and role. Works across all
    /// five roles, unlike staff provisioning which only creates staff
    /// accounts. Throws InvalidRoleException, UserNotFoundException, or
    /// DuplicateEmailException.
    /// </summary>
    Task<UserUpdateResult> UpdateUserAsync(Guid callerUserId, Guid userId, UpdateUserRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Permanently deletes an account and its records. Caller must be an
    /// active Admin (AdminRequiredException). Throws
    /// InvalidAccountDeletionException for the caller's own account, the last
    /// active Admin, or an account that recorded decisions on other
    /// people's applications (deactivate those instead); UserNotFoundException
    /// if it doesn't exist. Returns the deleted account for the audit trail.
    /// </summary>
    Task<UserProfileResponse> DeleteUserAsync(Guid callerUserId, Guid userId, CancellationToken cancellationToken = default);
}
