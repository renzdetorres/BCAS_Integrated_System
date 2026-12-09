using BCAS.Api.Data;
using BCAS.Api.Models;
using BCAS.Api.Services;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace BCAS.Api.Tests;

public class TwoStepSignInTests
{
    private sealed class FakeSecurity : IAccountSecurityRepository
    {
        public AccountSecurity State { get; set; } = new(true, false);
        public int Verified { get; private set; }
        public Task<AccountSecurity> GetAsync(Guid userId, CancellationToken cancellationToken = default) => Task.FromResult(State);
        public Task MarkEmailVerifiedAsync(Guid userId, CancellationToken cancellationToken = default) { Verified++; return Task.CompletedTask; }
        public Task SetTwoStepAsync(Guid userId, bool enabled, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task ResetEmailVerifiedAsync(Guid userId, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task RevokeTokenAsync(string tokenId, DateTime expiresAtUtc, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task<bool> IsTokenRevokedAsync(string tokenId, CancellationToken cancellationToken = default) => Task.FromResult(false);
    }

    private sealed class Mail : IEmailSender
    {
        public string? Body { get; private set; }
        public Task SendAsync(string toAddress, string subject, string body, CancellationToken cancellationToken = default) { Body = body; return Task.CompletedTask; }
        public string Code => System.Text.RegularExpressions.Regex.Match(Body!, @"\b\d{6}\b").Value;
    }

    private static (TwoStepSignInService Service, FakeSecurity Security, Mail Mail) Create(AccountSecurity state, string? signInCode = null)
    {
        var security = new FakeSecurity { State = state };
        var mail = new Mail();
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Security:SignInCode"] = signInCode })
            .Build();
        var service = new TwoStepSignInService(
            security, mail, new MemoryCache(new MemoryCacheOptions()), new AttemptLimiter(), configuration,
            new Microsoft.Extensions.Hosting.Internal.HostingEnvironment { EnvironmentName = "Production" }, NullLogger<TwoStepSignInService>.Instance);
        return (service, security, mail);
    }

    private static LoginResult Login(string role) => new()
    {
        User = new UserProfileResponse { UserId = Guid.NewGuid(), Role = role, Email = "someone@example.com", FirstName = "Sam" },
        Token = "token",
        ExpiresAtUtc = DateTime.UtcNow.AddHours(1),
    };

    [Theory]
    [InlineData("Applicant", true, false, true)]
    [InlineData("Applicant", false, false, true)]
    [InlineData("Applicant", true, true, true)]
    [InlineData("Admin", true, false, false)]
    [InlineData("Evaluator", true, false, false)]
    [InlineData("SupportStaff", false, false, false)]
    [InlineData("Accounting", true, false, false)]
    [InlineData("AcademicHead", true, false, false)]
    [InlineData("Admin", true, true, true)]
    public async Task A_code_is_asked_of_applicants_and_of_staff_only_if_they_turned_it_on(string role, bool verified, bool twoStep, bool asked)
    {
        var (service, _, _) = Create(new AccountSecurity(verified, twoStep));

        Assert.Equal(asked, await service.BeginAsync(Login(role)) is not null);
    }

    [Fact]
    public async Task The_host_can_switch_the_code_off_if_email_stops_working()
    {
        var (service, _, _) = Create(new AccountSecurity(true, false), signInCode: "false");

        Assert.Null(await service.BeginAsync(Login("Admin")));
        Assert.Null(await service.BeginAsync(Login("Applicant")));
    }

    [Fact]
    public async Task The_right_code_signs_in_once_and_verifies_the_email()
    {
        var (service, security, mail) = Create(new AccountSecurity(false, false));
        var challenge = (await service.BeginAsync(Login("Applicant")))!;

        Assert.NotNull(await service.CompleteAsync(challenge.ChallengeId, mail.Code));
        Assert.Equal(1, security.Verified);
        Assert.Null(await service.CompleteAsync(challenge.ChallengeId, mail.Code));
    }

    [Fact]
    public async Task Five_wrong_codes_end_the_challenge_even_if_the_next_one_is_right()
    {
        var (service, _, mail) = Create(new AccountSecurity(true, true));
        var challenge = (await service.BeginAsync(Login("Admin")))!;
        var wrong = mail.Code == "000000" ? "111111" : "000000";

        for (var i = 0; i < 5; i++) Assert.Null(await service.CompleteAsync(challenge.ChallengeId, wrong));

        Assert.Null(await service.CompleteAsync(challenge.ChallengeId, mail.Code));
    }

    [Fact]
    public async Task Only_a_few_codes_can_be_requested_in_a_short_time()
    {
        var (service, _, _) = Create(new AccountSecurity(true, true));
        var login = Login("Admin");

        for (var i = 0; i < 5; i++) await service.BeginAsync(login);

        await Assert.ThrowsAsync<TooManySignInCodesException>(() => service.BeginAsync(login));
    }
}
