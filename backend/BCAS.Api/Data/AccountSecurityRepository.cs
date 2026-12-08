using System.Data;
using Microsoft.Data.SqlClient;

namespace BCAS.Api.Data;

public sealed record AccountSecurity(bool EmailVerified, bool TwoStepEnabled);

/// <summary>Email verification, two-step sign-in and the list of signed-out logins.</summary>
public interface IAccountSecurityRepository
{
    Task<AccountSecurity> GetAsync(Guid userId, CancellationToken cancellationToken = default);

    Task MarkEmailVerifiedAsync(Guid userId, CancellationToken cancellationToken = default);

    Task SetTwoStepAsync(Guid userId, bool enabled, CancellationToken cancellationToken = default);

    /// <summary>The address changed without the owner proving it, so an applicant is asked for a code at the next sign-in.</summary>
    Task ResetEmailVerifiedAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>Remembers that a login was signed out until it would have expired anyway, and drops expired entries.</summary>
    Task RevokeTokenAsync(string tokenId, DateTime expiresAtUtc, CancellationToken cancellationToken = default);

    Task<bool> IsTokenRevokedAsync(string tokenId, CancellationToken cancellationToken = default);
}

public class AccountSecurityRepository : IAccountSecurityRepository
{
    private readonly IDbConnectionFactory _connectionFactory;

    public AccountSecurityRepository(IDbConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory;
    }

    public async Task<AccountSecurity> GetAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync(cancellationToken);
        await using var command = new SqlCommand("SELECT EmailVerifiedAt, TwoStepEnabled FROM dbo.Users WHERE UserId = @UserId;", connection);
        command.Parameters.Add(new SqlParameter("@UserId", SqlDbType.UniqueIdentifier) { Value = userId });
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken)
            ? new AccountSecurity(!reader.IsDBNull(0), reader.GetBoolean(1))
            : new AccountSecurity(true, false);
    }

    public Task MarkEmailVerifiedAsync(Guid userId, CancellationToken cancellationToken = default) =>
        ExecuteAsync(
            "UPDATE dbo.Users SET EmailVerifiedAt = SYSUTCDATETIME() WHERE UserId = @UserId AND EmailVerifiedAt IS NULL;",
            cancellationToken,
            new SqlParameter("@UserId", SqlDbType.UniqueIdentifier) { Value = userId });

    public Task ResetEmailVerifiedAsync(Guid userId, CancellationToken cancellationToken = default) =>
        ExecuteAsync(
            "UPDATE dbo.Users SET EmailVerifiedAt = NULL WHERE UserId = @UserId;",
            cancellationToken,
            new SqlParameter("@UserId", SqlDbType.UniqueIdentifier) { Value = userId });

    public Task SetTwoStepAsync(Guid userId, bool enabled, CancellationToken cancellationToken = default) =>
        ExecuteAsync(
            "UPDATE dbo.Users SET TwoStepEnabled = @Enabled WHERE UserId = @UserId;",
            cancellationToken,
            new SqlParameter("@UserId", SqlDbType.UniqueIdentifier) { Value = userId },
            new SqlParameter("@Enabled", SqlDbType.Bit) { Value = enabled });

    public Task RevokeTokenAsync(string tokenId, DateTime expiresAtUtc, CancellationToken cancellationToken = default) =>
        ExecuteAsync(
            @"DELETE FROM dbo.RevokedTokens WHERE ExpiresAt < SYSUTCDATETIME();
IF NOT EXISTS (SELECT 1 FROM dbo.RevokedTokens WHERE TokenId = @TokenId)
    INSERT INTO dbo.RevokedTokens (TokenId, ExpiresAt) VALUES (@TokenId, @ExpiresAt);",
            cancellationToken,
            new SqlParameter("@TokenId", SqlDbType.NVarChar, 64) { Value = tokenId },
            new SqlParameter("@ExpiresAt", SqlDbType.DateTime2) { Value = expiresAtUtc });

    public async Task<bool> IsTokenRevokedAsync(string tokenId, CancellationToken cancellationToken = default)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync(cancellationToken);
        await using var command = new SqlCommand("SELECT COUNT(*) FROM dbo.RevokedTokens WHERE TokenId = @TokenId;", connection);
        command.Parameters.Add(new SqlParameter("@TokenId", SqlDbType.NVarChar, 64) { Value = tokenId });
        return (int)(await command.ExecuteScalarAsync(cancellationToken))! > 0;
    }

    private async Task ExecuteAsync(string sql, CancellationToken cancellationToken, params SqlParameter[] parameters)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync(cancellationToken);
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddRange(parameters);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
