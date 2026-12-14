namespace Yamb.Domain.Exceptions;

public class DomainException : Exception
{
    public DomainErrorCode Code { get; }

    public DomainException(string message, DomainErrorCode code = DomainErrorCode.Unknown) : base(message)
    {
        Code = code;
    }
}
