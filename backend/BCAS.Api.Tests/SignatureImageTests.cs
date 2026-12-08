using BCAS.Api.Models;
using Xunit;

namespace BCAS.Api.Tests;

public class SignatureImageTests
{
    private static string Png(int extra = 16) =>
        "data:image/png;base64," + Convert.ToBase64String(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }.Concat(new byte[extra]).ToArray());

    [Fact]
    public void A_small_PNG_or_nothing_is_accepted()
    {
        Assert.True(new SignatureImageAttribute().IsValid(null));
        Assert.True(new SignatureImageAttribute().IsValid(Png()));
    }

    [Theory]
    [InlineData("Juan Dela Cruz")]
    [InlineData("data:image/svg+xml;base64,PHN2Zz4=")]
    [InlineData("data:image/png;base64,not base64!")]
    [InlineData("data:image/png;base64,aGVsbG8gd29ybGQ=")]
    [InlineData("javascript:alert(1)")]
    public void Anything_else_is_refused(string value) => Assert.False(new SignatureImageAttribute().IsValid(value));

    [Fact]
    public void An_oversized_picture_is_refused() => Assert.False(new SignatureImageAttribute().IsValid(Png(SignatureImageAttribute.MaxLength)));
}
