namespace BCAS.Api.Exceptions;

/// <summary>
/// Thrown when a staff or Admin account resets or changes to a password that only meets the applicant rule. It is a
/// kind of NewPasswordSameAsCurrentException, so every endpoint that already answers that with a "Choose a different
/// password" 400 answers this one the same way.
/// </summary>
public class StaffPasswordRuleException : NewPasswordSameAsCurrentException
{
    public StaffPasswordRuleException(string problem)
        : base(problem)
    {
    }
}
