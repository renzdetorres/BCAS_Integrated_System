using BCAS.Api.Services;
using Xunit;

namespace BCAS.Api.Tests;

public class TrustedDeviceTests
{
    private const string Key = "a-test-signing-key-that-is-long-enough-123";
    private static readonly Guid User = Guid.NewGuid();
    private static readonly DateTime Now = new(2026, 12, 8, 8, 0, 0, DateTimeKind.Utc);

    private static string Token() => TrustedDevice.Issue(User, "maria@school.test", "fingerprint-1", Now + TrustedDevice.Lifetime, Key);

    private static bool Valid(string? token, Guid? user = null, string email = "maria@school.test", string fingerprint = "fingerprint-1", int daysLater = 1, string key = Key) =>
        TrustedDevice.IsValid(token, user ?? User, email, fingerprint, Now.AddDays(daysLater), key);

    [Fact]
    public void A_remembered_device_counts_for_thirty_days()
    {
        Assert.True(Valid(Token()));
        Assert.True(Valid(Token(), daysLater: 29));
        Assert.False(Valid(Token(), daysLater: 31));
    }

    [Fact]
    public void It_belongs_to_one_account_and_ends_when_the_password_or_email_changes()
    {
        Assert.False(Valid(Token(), user: Guid.NewGuid()));
        Assert.False(Valid(Token(), fingerprint: "fingerprint-2"));
        Assert.False(Valid(Token(), email: "new@school.test"));
    }

    [Fact]
    public void It_cannot_be_forged_or_stretched()
    {
        var parts = Token().Split('.');

        Assert.False(Valid($"{long.Parse(parts[0]) + 86400}.{parts[1]}"));
        Assert.False(Valid(Token(), key: "another-signing-key-that-is-also-long-456"));
        Assert.False(Valid("nonsense"));
        Assert.False(Valid(null));
    }
}
