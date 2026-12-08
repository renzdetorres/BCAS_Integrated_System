namespace BCAS.Api.Exceptions;

public class InvalidAdminChangeException : Exception
{
    public InvalidAdminChangeException(string message)
        : base(message)
    {
    }
}
