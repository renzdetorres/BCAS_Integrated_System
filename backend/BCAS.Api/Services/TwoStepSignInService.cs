using System.IdentityModel.Tokens.Jwt;
using System.Security.Cryptography;
using System.Text;
using BCAS.Api.Data;
using BCAS.Api.Models;
using Microsoft.Extensions.Caching.Memory;

namespace BCAS.Api.Services;

/// <summary>
/// The second step of signing in: a six-digit code sent by email. It is always asked of applicants; the Admin and staff
/// sign in with their password alone unless they switch the code on for their own account. The login is held back until
/// the code is right. (With the requirement switched off on the host, only applicants who have not yet shown that their
/// email works, and people who turned it on, are asked.)
/// </summary>
public interface ITwoStepSignInService
{
    /// <summary>
    /// Null when this sign-in needs no code (not required, or the device is remembered). Otherwise sends one and returns
    /// the challenge to answer.
    /// </summary>
    Task<SignInChallengeResponse?> BeginAsync(LoginResult login, string? deviceToken = null, CancellationToken cancellationToken = default);

    /// <summary>The cookie value that remembers this device for the account that just signed in.</summary>
    (string Token, DateTime ExpiresAtUtc) RememberDevice(LoginResult login);

    /// <summary>The held login when the code is right; null when it is wrong, expired or tried too often.</summary>
    Task<LoginResult?> CompleteAsync(string challengeId, string code, CancellationToken cancellationToken = default);
}

public class TwoStepSignInService : ITwoStepSignInService
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);
    private const int MaxTries = 5;
    private const int MaxCodesPerWindow = 5;

    private readonly IAccountSecurityRepository _security;
    private readonly IEmailSender _email;
    private readonly IMemoryCache _cache;
    private readonly AttemptLimiter _limiter;
    private readonly IConfiguration _configuration;
    private readonly IHostEnvironment _environment;
    private readonly ILogger<TwoStepSignInService> _logger;

    public TwoStepSignInService(
        IAccountSecurityRepository security, IEmailSender email, IMemoryCache cache, AttemptLimiter limiter,
        IConfiguration configuration, IHostEnvironment environment, ILogger<TwoStepSignInService> logger)
    {
        _configuration = configuration;
        _environment = environment;
        _logger = logger;
        _security = security;
        _email = email;
        _cache = cache;
        _limiter = limiter;
    }

    private sealed class Pending
    {
        public required LoginResult Login { get; init; }
        public required byte[] CodeHash { get; init; }
        public int Tries;
    }

    /// <summary>
    /// Whether applicants must use a code at every sign-in. It is on unless the host sets Security__SignInCode=false, the
    /// way back in if the mail server stops working and nobody can receive a code.
    /// </summary>
    public static bool CodeEnforced(IConfiguration configuration) =>
        !string.Equals(configuration["Security:SignInCode"], "false", StringComparison.OrdinalIgnoreCase);

    /// <summary>The code cannot be turned off by the account itself: applicants only, while the host has it on.</summary>
    public static bool IsMandatoryFor(string role, IConfiguration configuration) =>
        role == "Applicant" && CodeEnforced(configuration);

    private static string Key(string challengeId) => $"signin-code:{challengeId}";
    private static byte[] Hash(string code) => SHA256.HashData(Encoding.UTF8.GetBytes(code));

    // The password fingerprint travels inside the held login, so a remembered device ends when the password changes.
    private static string FingerprintOf(LoginResult login)
    {
        var handler = new JwtSecurityTokenHandler();
        return handler.CanReadToken(login.Token)
            ? handler.ReadJwtToken(login.Token).Claims.FirstOrDefault(c => c.Type == PasswordFingerprint.ClaimType)?.Value ?? string.Empty
            : string.Empty;
    }

    private string SigningKey => _configuration["Jwt:SigningKey"] ?? string.Empty;

    public (string Token, DateTime ExpiresAtUtc) RememberDevice(LoginResult login)
    {
        var expiresAtUtc = DateTime.UtcNow + TrustedDevice.Lifetime;
        return (TrustedDevice.Issue(login.User.UserId, login.User.Email, FingerprintOf(login), expiresAtUtc, SigningKey), expiresAtUtc);
    }

    public async Task<SignInChallengeResponse?> BeginAsync(LoginResult login, string? deviceToken = null, CancellationToken cancellationToken = default)
    {
        if (SigningKey.Length > 0 && TrustedDevice.IsValid(deviceToken, login.User.UserId, login.User.Email, FingerprintOf(login), DateTime.UtcNow, SigningKey))
        {
            return null;
        }

        var state = await _security.GetAsync(login.User.UserId, cancellationToken);
        var unverifiedApplicant = login.User.Role == "Applicant" && !state.EmailVerified;
        if (!unverifiedApplicant && !state.TwoStepEnabled && !IsMandatoryFor(login.User.Role, _configuration))
        {
            return null;
        }

        if (!_limiter.TryRecord($"signin-code:{login.User.UserId}", MaxCodesPerWindow, Lifetime))
        {
            throw new TooManySignInCodesException();
        }

        var code = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
        var challengeId = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
        _cache.Set(Key(challengeId), new Pending { Login = login, CodeHash = Hash(code) }, Lifetime);

        // A developer machine usually has no mail server, so the code is shown in the console there, and only there.
        if (_environment.IsDevelopment())
        {
            _logger.LogInformation("[DEV ONLY] Sign-in code for {Email}: {Code}", login.User.Email, code);
        }

        try
        {
            await _email.SendAsync(
                login.User.Email,
                "Your BCAS sign-in code",
                $"Hi {login.User.FirstName},\n\nYour sign-in code is {code}. It works for {Lifetime.TotalMinutes:0} minutes.\n\n" +
                "If you did not just try to sign in, change your password.",
                cancellationToken);
        }
        catch (Exception ex) when (_environment.IsDevelopment() && ex is not OperationCanceledException)
        {
            _logger.LogWarning("The sign-in code email was not sent: {Message}", ex.Message);
        }

        return new SignInChallengeResponse
        {
            ChallengeId = challengeId,
            Message = unverifiedApplicant
                ? "To confirm your email address, enter the 6-digit code we just sent to it."
                : "Enter the 6-digit code we just sent to your email.",
        };
    }

    public async Task<LoginResult?> CompleteAsync(string challengeId, string code, CancellationToken cancellationToken = default)
    {
        if (!_cache.TryGetValue(Key(challengeId), out Pending? pending) || pending is null)
        {
            return null;
        }

        if (Interlocked.Increment(ref pending.Tries) > MaxTries)
        {
            _cache.Remove(Key(challengeId));
            return null;
        }

        if (!CryptographicOperations.FixedTimeEquals(pending.CodeHash, Hash(code.Trim())))
        {
            return null;
        }

        _cache.Remove(Key(challengeId));
        // Reading the code from the inbox is the proof that the address is theirs.
        await _security.MarkEmailVerifiedAsync(pending.Login.User.UserId, cancellationToken);
        return pending.Login;
    }
}

public class TooManySignInCodesException : Exception
{
    public TooManySignInCodesException()
        : base("Too many sign-in codes were sent. Wait 10 minutes and try again.")
    {
    }
}
