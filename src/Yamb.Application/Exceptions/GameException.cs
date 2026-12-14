using Yamb.Domain.Exceptions;

namespace Yamb.Application.Exceptions;

public class GameException : Exception
{
    public GameException(string message, string? code = null) : base(message)
    {
        Code = code;
    }

    public GameException(string message, Exception innerException, string? code = null)
        : base(message, innerException)
    {
        Code = code;
    }

    public string? Code { get; }
}

public class GameNotFoundException : GameException
{
    public GameNotFoundException(Guid gameId)
        : base($"No saved game found with id {gameId}.", ErrorCode.GameNotFound)
    {
    }
}
