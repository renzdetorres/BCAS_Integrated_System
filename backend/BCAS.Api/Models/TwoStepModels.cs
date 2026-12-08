using System.ComponentModel.DataAnnotations;

namespace BCAS.Api.Models;

/// <summary>Returned instead of a signed-in user while the emailed code is still to be entered.</summary>
public class SignInChallengeResponse
{
    public string ChallengeId { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
}

public class VerifySignInCodeRequest
{
    [Required]
    [StringLength(100)]
    public string? ChallengeId { get; set; }

    [Required]
    [RegularExpression(@"^\s*\d{6}\s*$", ErrorMessage = "Enter the 6-digit code.")]
    public string? Code { get; set; }

    /// <summary>Do not ask for a code on this device for the next 30 days.</summary>
    public bool RememberDevice { get; set; }
}

public class TwoStepSettingResponse
{
    public bool Enabled { get; set; }

    /// <summary>True when every sign-in needs a code, whatever this account's own setting says.</summary>
    public bool Required { get; set; }
}

public class SetTwoStepRequest
{
    [Required]
    public bool? Enabled { get; set; }

    [Required]
    public string? CurrentPassword { get; set; }
}
