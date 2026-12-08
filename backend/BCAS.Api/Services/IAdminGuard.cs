namespace BCAS.Api.Services;

public interface IAdminGuard
{
    /// <summary>Whether the account is an active Admin, read fresh from the database.</summary>
    Task<bool> IsAdminAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>Throws AdminRequiredException unless the account is an active Admin.</summary>
    Task EnsureAsync(Guid userId, string action, CancellationToken cancellationToken = default);
}
