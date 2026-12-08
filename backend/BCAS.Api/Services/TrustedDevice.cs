using System.Security.Cryptography;
using System.Text;

namespace BCAS.Api.Services;

/// <summary>
/// "Remember this device": a signed note kept in a cookie that says this browser already passed the emailed code for
/// one account. It stops counting after <see cref="Lifetime"/>, and as soon as that account's password or email changes.
/// Nothing is stored on the server, and the note cannot be made or altered without the site's signing key.
/// </summary>
public static class TrustedDevice
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(30);

    public static string Issue(Guid userId, string email, string passwordFingerprint, DateTime expiresAtUtc, string signingKey)
    {
        var expires = new DateTimeOffset(DateTime.SpecifyKind(expiresAtUtc, DateTimeKind.Utc)).ToUnixTimeSeconds();
        return $"{expires}.{Sign(userId, email, passwordFingerprint, expires, signingKey)}";
    }

    public static bool IsValid(string? token, Guid userId, string email, string passwordFingerprint, DateTime utcNow, string signingKey)
    {
        var parts = token?.Split('.');
        if (parts is not { Length: 2 } || !long.TryParse(parts[0], out var expires))
        {
            return false;
        }

        if (expires <= new DateTimeOffset(DateTime.SpecifyKind(utcNow, DateTimeKind.Utc)).ToUnixTimeSeconds())
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(
            Encoding.ASCII.GetBytes(parts[1]),
            Encoding.ASCII.GetBytes(Sign(userId, email, passwordFingerprint, expires, signingKey)));
    }

    private static string Sign(Guid userId, string email, string passwordFingerprint, long expires, string signingKey)
    {
        // A key of its own, derived from the site's key, so this can never be mistaken for a login token.
        var key = HMACSHA256.HashData(Encoding.UTF8.GetBytes(signingKey), Encoding.UTF8.GetBytes("trusted-device"));
        var data = $"{userId:N}|{email.Trim().ToLowerInvariant()}|{passwordFingerprint}|{expires}";
        return Convert.ToHexString(HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(data)));
    }
}
