using Yamb.Application.DTOs;
using Yamb.Application.Exceptions;
using Yamb.Application.Interfaces;
using Yamb.Domain.Enums;

namespace Yamb.Presentation.Wpf.Lan;

public sealed class RemoteGameService : IGameService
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

    public Task<string> ExportSavedGamesAsync() =>
        throw new NotSupportedException("Remote client cannot export saved games.");

    public Task<int> ImportSavedGamesAsync(string json) =>
        throw new NotSupportedException("Remote client cannot import saved games.");

    public async Task<int> PreviewScoreAsync(Guid gameId, int playerIndex, Row row)
    {
        var moves = await GetAnnouncementCandidatesAsync(gameId, playerIndex);
        var match = moves.FirstOrDefault(m => m.Row == row);
        if (match is not null) return match.PreviewScore;
        var game = await GetGameAsync(gameId);
        // fallback: not used by UI
        return 0;
    }

    private async Task<GameDto> RequestGameAsync(LanRequest request)
    {
        var response = await _connection.SendAsync(request);
        if (!response.Ok || response.Game is null)
            throw new GameException(response.Error ?? "LAN request failed.");
        return response.Game;
    }

    private async Task<IReadOnlyList<AvailableMoveDto>> RequestMovesAsync(LanRequest request)
    {
        var response = await _connection.SendAsync(request);
        if (!response.Ok)
            throw new GameException(response.Error ?? "LAN request failed.");
        return response.Moves ?? new List<AvailableMoveDto>();
    }
}
