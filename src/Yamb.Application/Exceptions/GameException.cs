namespace Yamb.Application.Exceptions;

public enum GameErrorCode
{
    Unknown = 0,
    GameNotFound,
    InvalidState,
    InvalidRequest
}

public class GameException : Exception
{
    public GameErrorCode Code { get; }

    public GameException(string message, GameErrorCode code = GameErrorCode.Unknown) : base(message)
    {
        Code = code;
    }

    public GameException(string message, Exception innerException, GameErrorCode code = GameErrorCode.Unknown)
        : base(message, innerException)
    {
        Code = code;
    }
}

public class GameNotFoundException : GameException
{
    public GameNotFoundException(Guid gameId)
        : base($"No saved game found with id {gameId}.", GameErrorCode.GameNotFound)
    {
    }
}
