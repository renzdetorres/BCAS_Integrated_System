namespace BCAS.Api.Exceptions;

/// <summary>An email change is waiting for the code sent to the new address (answered with 428).</summary>
public class EmailConfirmationRequiredException : Exception
{
    public EmailConfirmationRequiredException(string message)
        : base(message)
    {
    }
}
