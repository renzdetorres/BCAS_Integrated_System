using BCAS.Api.Data;
using BCAS.Api.Exceptions;

namespace BCAS.Api.Services;

public class AdminGuard : IAdminGuard
{
    private readonly IUserRepository _userRepository;

    public AdminGuard(IUserRepository userRepository)
    {
        _userRepository = userRepository;
    }

    // Checked against the database on every call rather than a login-time
    // claim, so deactivating an Admin takes effect immediately.
    public async Task<bool> IsAdminAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var user = await _userRepository.GetByIdAsync(userId, cancellationToken);
        return user is { IsActive: true, RoleName: "Admin" };
    }

    public async Task EnsureAsync(Guid userId, string action, CancellationToken cancellationToken = default)
    {
        if (!await IsAdminAsync(userId, cancellationToken))
        {
            throw new AdminRequiredException(action);
        }
    }
}
