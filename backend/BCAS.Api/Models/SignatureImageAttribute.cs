using System.ComponentModel.DataAnnotations;

namespace BCAS.Api.Models;

/// <summary>
/// A signature drawn on screen: a small PNG as a data URL, or nothing. Anything else is refused, so the value is
/// always safe to show as an image.
/// </summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class SignatureImageAttribute : ValidationAttribute
{
    private const string Prefix = "data:image/png;base64,";
    public const int MaxLength = 200_000;

    public SignatureImageAttribute()
        : base("The signature could not be read. Clear it and sign again.")
    {
    }

    public override bool IsValid(object? value)
    {
        if (value is null) return true;
        if (value is not string text || text.Length > MaxLength || !text.StartsWith(Prefix, StringComparison.Ordinal)) return false;

        var data = text.AsSpan(Prefix.Length);
        var buffer = new byte[data.Length];
        // A real PNG starts with these eight bytes.
        return Convert.TryFromBase64Chars(data, buffer, out var length)
            && length > 8
            && buffer.AsSpan(0, 8).SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A });
    }
}
