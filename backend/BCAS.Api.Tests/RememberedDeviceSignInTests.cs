using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using BCAS.Api.Data;
using BCAS.Api.Models;
using BCAS.Api.Services;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace BCAS.Api.Tests;

/// <summary>A remembered device skips the code at sign-in, until the account's password changes.</summary>
public class RememberedDeviceSignInTests
{
    private sealed class Security : IAccountSecurityRepository
    {
        public Task<AccountSecurity> GetAsync(Guid userId, CancellationToken cancellationToken = default) => Task.FromResult(new AccountSecurity(true, false));
        public Task MarkEmailVerifiedAsync(Guid userId, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task SetTwoStepAsync(Guid userId, bool enabled, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task ResetEmailVerifiedAsync(Guid userId, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task RevokeTokenAsync(string tokenId, DateTime expiresAtUtc, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task<bool> IsTokenRevokedAsync(string tokenId, CancellationToken cancellationToken = default) => Task.FromResult(false);
    }

    private sealed class Mail : IEmailSender
    {
        public int Sent { get; private set; }
        public Task SendAsync(string toAddress, string subject, string body, CancellationToken cancellationToken = default)
        {
            Sent++;
            return Task.CompletedTask;
        }
    }

    private static LoginResult Login(Guid userId, string passwordFingerprint) => new()
    {
        User = new UserProfileResponse { UserId = userId, Role = "Applicant", Email = "maria@school.test", FirstName = "Maria" },
        Token = new JwtSecurityTokenHandler().WriteToken(new JwtSecurityToken(claims: new[] { new Claim(PasswordFingerprint.ClaimType, passwordFingerprint) })),
        ExpiresAtUtc = DateTime.UtcNow.AddHours(1),
    };

    [Fact]
    public async Task No_code_is_sent_to_a_remembered_device_until_the_password_changes()
    {
        var mail = new Mail();
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Jwt:SigningKey"] = "a-test-signing-key-that-is-long-enough-123" })
            .Build();
        var service = new TwoStepSignInService(
            new Security(), mail, new MemoryCache(new MemoryCacheOptions()), new AttemptLimiter(), configuration,
            new Microsoft.Extensions.Hosting.Internal.HostingEnvironment { EnvironmentName = "Production" }, NullLogger<TwoStepSignInService>.Instance);
        var user = Guid.NewGuid();
        var device = service.RememberDevice(Login(user, "old-password")).Token;

        Assert.Null(await service.BeginAsync(Login(user, "old-password"), device));
        Assert.Equal(0, mail.Sent);

        Assert.NotNull(await service.BeginAsync(Login(user, "new-password"), device));
        Assert.NotNull(await service.BeginAsync(Login(Guid.NewGuid(), "old-password"), device));
        Assert.Equal(2, mail.Sent);
    }
}
