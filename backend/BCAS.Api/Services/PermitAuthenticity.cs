using System.Security.Cryptography;
using System.Text;

namespace BCAS.Api.Services;

/// <summary>
/// The verification code printed on a released exam permit. It is worked out from the permit number and the holder with
/// a secret key only the server has, so a permit that was edited, or made up, shows a code that does not match when staff
/// check it at the exam room door.
/// </summary>
public static class PermitAuthenticity
{
    // Letters and digits without the ones that are easy to misread (0/O, 1/I).
    private const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    private static byte[] _key = Encoding.UTF8.GetBytes("bcas-permit-development-key");

    /// <summary>Uses the site's own signing key, so each deployment prints codes nobody else can compute.</summary>
    public static void Configure(string? signingKey)
    {
        if (!string.IsNullOrWhiteSpace(signingKey))
        {
            _key = Encoding.UTF8.GetBytes("permit-code:" + signingKey);
        }
    }

    /// <summary>The code for this holder and permit number, in the form XXXX-XXXX.</summary>
    public static string CodeFor(Guid userId, string permitNumber)
    {
        using var hmac = new HMACSHA256(_key);
        var hash = hmac.ComputeHash(Encoding.UTF8.GetBytes($"{userId:N}|{permitNumber.Trim().ToUpperInvariant()}"));
        var code = new StringBuilder(9);
        for (var i = 0; i < 8; i++)
        {
            if (i == 4) code.Append('-');
            code.Append(Alphabet[hash[i] % Alphabet.Length]);
        }

        return code.ToString();
    }

    /// <summary>True when the typed code is the right one for this permit. Spaces, dashes and case are ignored.</summary>
    public static bool Matches(Guid userId, string permitNumber, string? typedCode)
    {
        static string Clean(string value) => new(value.Where(char.IsLetterOrDigit).ToArray());

        var expected = Encoding.UTF8.GetBytes(Clean(CodeFor(userId, permitNumber)));
        var actual = Encoding.UTF8.GetBytes(Clean((typedCode ?? string.Empty).ToUpperInvariant()));
        return expected.Length == actual.Length && CryptographicOperations.FixedTimeEquals(expected, actual);
    }
}
