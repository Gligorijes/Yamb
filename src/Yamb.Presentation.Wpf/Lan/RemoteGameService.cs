using Yamb.Application.DTOs;
using Yamb.Application.Exceptions;
using Yamb.Application.Interfaces;
using Yamb.Domain.Enums;

namespace Yamb.Presentation.Wpf.Lan;

public interface ILanRemoteService : IGameService
{
    Task<Guid> GetCurrentGameIdAsync();
    Task<GameDto> GetCurrentGameAsync();
    Task PingAsync();
    Task RequestRematchAsync(Guid gameId);
}

public sealed class RemoteGameService : ILanRemoteService
{
    private readonly LanClientConnection _connection;

    public RemoteGameService(LanClientConnection connection)
    {
        _connection = connection;
    }

    public Task<GameDto> StartGameAsync(StartGameCommand command) =>
        throw new NotSupportedException("Remote client cannot start a game.");

    public Task<IReadOnlyList<GameSummaryDto>> ListGamesAsync() =>
        Task.FromResult<IReadOnlyList<GameSummaryDto>>(Array.Empty<GameSummaryDto>());

    public Task DeleteGameAsync(Guid gameId) => Task.CompletedTask;

    public async Task<GameDto> GetGameAsync(Guid gameId) =>
        await RequestGameAsync(new LanRequest { Method = LanMethod.GetGame, GameId = gameId });

    public async Task<GameDto> RollDiceAsync(Guid gameId, int playerIndex) =>
        await RequestGameAsync(new LanRequest { Method = LanMethod.RollDice, GameId = gameId, PlayerIndex = playerIndex });

    public async Task<GameDto> ToggleHoldAsync(Guid gameId, int playerIndex, int dieIndex) =>
        await RequestGameAsync(new LanRequest { Method = LanMethod.ToggleHold, GameId = gameId, PlayerIndex = playerIndex, DieIndex = dieIndex });

    public async Task<GameDto> AnnounceAsync(Guid gameId, int playerIndex, Row row) =>
        await RequestGameAsync(new LanRequest { Method = LanMethod.Announce, GameId = gameId, PlayerIndex = playerIndex, Row = row });

    public async Task<GameDto> WriteScoreAsync(Guid gameId, int playerIndex, Column column, Row row) =>
        await RequestGameAsync(new LanRequest { Method = LanMethod.WriteScore, GameId = gameId, PlayerIndex = playerIndex, Column = column, Row = row });

    public async Task<IReadOnlyList<AvailableMoveDto>> GetAvailableMovesAsync(Guid gameId, int playerIndex) =>
        await RequestMovesAsync(new LanRequest { Method = LanMethod.GetAvailableMoves, GameId = gameId, PlayerIndex = playerIndex });

    public async Task<IReadOnlyList<AvailableMoveDto>> GetAnnouncementCandidatesAsync(Guid gameId, int playerIndex) =>
        await RequestMovesAsync(new LanRequest { Method = LanMethod.GetAnnouncementCandidates, GameId = gameId, PlayerIndex = playerIndex });

    public async Task<int> PreviewScoreAsync(Guid gameId, int playerIndex, Row row)
    {
        var response = await _connection.SendAsync(new LanRequest
        {
            Method = LanMethod.PreviewScore,
            GameId = gameId,
            PlayerIndex = playerIndex,
            Row = row
        });
        EnsureSuccess(response);
        return response.PreviewScore ?? throw new LanException(LanErrorCode.ServerError, "Host did not return a preview score.");
    }

    public async Task<Guid> GetCurrentGameIdAsync()
    {
        var response = await _connection.SendAsync(new LanRequest { Method = LanMethod.GetSession });
        EnsureSuccess(response);
        if (response.CurrentGameId is not { } gameId || gameId == Guid.Empty)
            throw new LanException(LanErrorCode.NoGame);
        return gameId;
    }

    public async Task<GameDto> GetCurrentGameAsync()
    {
        Guid gameId = await GetCurrentGameIdAsync();
        return await GetGameAsync(gameId);
    }

    public async Task PingAsync()
    {
        var response = await _connection.SendAsync(new LanRequest { Method = LanMethod.Ping });
        EnsureSuccess(response);
    }

    public async Task RequestRematchAsync(Guid gameId)
    {
        var response = await _connection.SendAsync(new LanRequest
        {
            Method = LanMethod.RequestRematch,
            GameId = gameId
        });
        EnsureSuccess(response);
    }

    public Task<string> ExportSavedGamesAsync() =>
        throw new NotSupportedException("Remote client cannot export saved games.");

    public Task<int> ImportSavedGamesAsync(string json) =>
        throw new NotSupportedException("Remote client cannot import saved games.");

    private async Task<GameDto> RequestGameAsync(LanRequest request)
    {
        var response = await _connection.SendAsync(request);
        EnsureSuccess(response);
        return response.Game ?? throw new LanException(
            response.ErrorCode == LanErrorCode.None ? LanErrorCode.ServerError : response.ErrorCode);
    }

    private async Task<IReadOnlyList<AvailableMoveDto>> RequestMovesAsync(LanRequest request)
    {
        var response = await _connection.SendAsync(request);
        EnsureSuccess(response);
        return response.Moves ?? new List<AvailableMoveDto>();
    }

    private static void EnsureSuccess(LanResponse response)
    {
        if (response.Ok) return;

        LanErrorCode code = response.ErrorCode != LanErrorCode.None
            ? response.ErrorCode
            : LanException.FromLegacyMessage(response.Error);
        if (code == LanErrorCode.None) code = LanErrorCode.ServerError;

        switch (code)
        {
            case LanErrorCode.InvalidRequest:
                throw new GameException(response.Error ?? LanException.DefaultMessage(code), GameErrorCode.InvalidRequest);
            case LanErrorCode.GameNotFound:
                throw new GameException(response.Error ?? LanException.DefaultMessage(code), GameErrorCode.GameNotFound);
            case LanErrorCode.InvalidMove:
            case LanErrorCode.GameOver:
            case LanErrorCode.InvalidState:
                throw new GameException(response.Error ?? LanException.DefaultMessage(code), GameErrorCode.InvalidState);
            default:
                throw new LanException(code, response.Error);
        }
    }
}
