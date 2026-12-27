using Yamb.Application.DTOs;
using Yamb.Application.Interfaces;
using Yamb.Domain.Enums;

namespace Yamb.Presentation.Wpf;

/// <summary>
/// Session-scoped state and operations around a single game: last snapshot,
/// whose turn it is, available move previews and LAN resync after errors.
/// Owned by <see cref="ViewModels.GameViewModel"/> so the ViewModel remains the
/// single source of truth while views stay free of service orchestration logic.
/// </summary>
public sealed class GameSession
{
    private readonly IGameService _service;
    private readonly Dictionary<(int PlayerIndex, Column Column, Row Row), int> _availableMoves = new();

    public GameSession(IGameService service, Guid gameId, int localPlayerIndex, bool isLan)
    {
        _service = service;
        GameId = gameId;
        LocalPlayerIndex = localPlayerIndex;
        IsLan = isLan;
    }

    public Guid GameId { get; }
    public int LocalPlayerIndex { get; }
    public bool IsLan { get; }
    public GameDto? LastGame { get; private set; }
    public int AvailableMoveCount => _availableMoves.Count;

    internal void SetLastGame(GameDto? game) => LastGame = game;

    public bool IsLocalTurn(GameDto game)
    {
        if (game.Mode == GameMode.VersusComputer)
            return game.CurrentPlayerIndex == 0;
        if (IsLan)
            return game.CurrentPlayerIndex == LocalPlayerIndex;
        return true; // hotseat: current player acts locally
    }

    public bool IsWaitingForRemote(GameDto game)
    {
        if (game.Mode == GameMode.VersusComputer)
            return game.CurrentPlayerIndex == 1;
        if (IsLan)
            return game.CurrentPlayerIndex != LocalPlayerIndex;
        return false;
    }

    public static bool IsBotTurn(GameDto game) =>
        game.Mode == GameMode.VersusComputer && game.CurrentPlayerIndex == 1;

    public bool ContainsMove(int playerIndex, Column column, Row row) =>
        _availableMoves.ContainsKey((playerIndex, column, row));

    public bool TryGetPreview(int playerIndex, Column column, Row row, out int score) =>
        _availableMoves.TryGetValue((playerIndex, column, row), out score);

    public bool HasAvailableColumn(int playerIndex, Column column) =>
        _availableMoves.Keys.Any(key => key.PlayerIndex == playerIndex && key.Column == column);

    public async Task<GameDto> RefreshAsync(GameDto? knownGame = null)
    {
        var game = knownGame ?? await _service.GetGameAsync(GameId);
        LastGame = game;
        _availableMoves.Clear();
        if (!game.IsGameOver && game.RollNumber > 0 && IsLocalTurn(game))
        {
            var moves = await _service.GetAvailableMovesAsync(GameId, game.CurrentPlayerIndex);
            foreach (var move in moves)
            {
                _availableMoves[(game.CurrentPlayerIndex, move.Column, move.Row)] = move.PreviewScore;
            }
        }

        return game;
    }

    public async Task<GameDto> RollDiceAsync(int playerIndex)
    {
        var game = await _service.RollDiceAsync(GameId, playerIndex);
        LastGame = game;
        return game;
    }

    public async Task<GameDto> ToggleHoldAsync(int playerIndex, int dieIndex)
    {
        var game = await _service.ToggleHoldAsync(GameId, playerIndex, dieIndex);
        LastGame = game;
        return game;
    }

    public async Task<GameDto> AnnounceAsync(int playerIndex, Row row)
    {
        var game = await _service.AnnounceAsync(GameId, playerIndex, row);
        LastGame = game;
        return game;
    }

    public async Task<GameDto> WriteScoreAsync(int playerIndex, Column column, Row row)
    {
        var game = await _service.WriteScoreAsync(GameId, playerIndex, column, row);
        LastGame = game;
        return game;
    }

    /// <summary>
    /// Best-effort state resync after a failed request (for example a dropped LAN
    /// connection where the move outcome is unknown).
    /// </summary>
    public async Task<bool> TryResyncAsync()
    {
        try
        {
            await RefreshAsync();
            return true;
        }
        catch (Exception ex)
        {
            AppLog.Write("LAN resync after error", ex);
            return false;
        }
    }
}
