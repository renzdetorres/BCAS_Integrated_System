namespace BCAS.Api.Exceptions;

public class AdminRequiredException : Exception
{
    public AdminRequiredException(string action)
        : base($"Only an active Admin can {action}.")
    {
    }
}
