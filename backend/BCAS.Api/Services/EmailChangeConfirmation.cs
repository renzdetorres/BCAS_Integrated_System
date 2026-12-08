using System.Security.Cryptography;
using System.Text;
using BCAS.Api.Data;
using BCAS.Api.Exceptions;
using Microsoft.Extensions.Caching.Memory;

namespace BCAS.Api.Services;

/// <summary>
/// A new email address takes effect only after the person types the code that was sent to it, so a typing mistake
/// cannot lock them out and nobody can point an account at an inbox they do not control.
/// </summary>
public interface IEmailChangeConfirmation
{
    /// <summary>
    /// Returns when <paramref name="code"/> is the one sent to <paramref name="newEmail"/>. With no code, sends one.
    /// Throws <see cref="EmailConfirmationRequiredException"/> in every other case.
    /// </summary>
    Task RequireAsync(Guid userId, string newEmail, string? code, CancellationToken cancellationToken = default);
}

public class EmailChangeConfirmation : IEmailChangeConfirmation
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);
    private const int MaxTries = 5;
    private const int MaxCodesPerWindow = 5;

    private readonly IUserRepository _users;
    private readonly IEmailSender _email;
    private readonly IMemoryCache _cache;
    private readonly AttemptLimiter _limiter;

    public EmailChangeConfirmation(IUserRepository users, IEmailSender email, IMemoryCache cache, AttemptLimiter limiter)
    {
        _users = users;
        _email = email;
        _cache = cache;
        _limiter = limiter;
    }

    private sealed class Pending
    {
        public required string Email { get; init; }
        public required byte[] CodeHash { get; init; }
        public int Tries;
    }

    private static byte[] Hash(string code) => SHA256.HashData(Encoding.UTF8.GetBytes(code));

    public async Task RequireAsync(Guid userId, string newEmail, string? code, CancellationToken cancellationToken = default)
    {
        var address = newEmail.Trim().ToLowerInvariant();
        var key = $"email-change:{userId}";

        if (string.IsNullOrWhiteSpace(code))
        {
            if (await _users.EmailExistsAsync(address, cancellationToken))
            {
                throw new DuplicateEmailException(address);
            }

            if (!_limiter.TryRecord(key, MaxCodesPerWindow, Lifetime))
            {
                throw new EmailConfirmationRequiredException("Too many codes were sent. Wait 10 minutes and try again.");
            }

            var fresh = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
            _cache.Set(key, new Pending { Email = address, CodeHash = Hash(fresh) }, Lifetime);
            try
            {
                await _email.SendAsync(
                    address,
                    "Confirm your new BCAS email",
                    $"Your confirmation code is {fresh}. It works for {Lifetime.TotalMinutes:0} minutes.\n\n" +
                    "If you did not ask to use this address for a BCAS account, ignore this message.",
                    cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                throw new EmailConfirmationRequiredException("We could not send a code to that address. Check it and try again.");
            }

            throw new EmailConfirmationRequiredException($"We sent a 6-digit code to {address}. Enter it, then save again.");
        }

        if (!_cache.TryGetValue(key, out Pending? pending) || pending is null || pending.Email != address
            || Interlocked.Increment(ref pending.Tries) > MaxTries
            || !CryptographicOperations.FixedTimeEquals(pending.CodeHash, Hash(code.Trim())))
        {
            throw new EmailConfirmationRequiredException("That code is wrong or has expired. Clear the code box and save to get a new one.");
        }

        _cache.Remove(key);
    }
}
