using Yamb.Application.DTOs;
using Yamb.Application.Interfaces;
using Yamb.Application.Models;
using Yamb.Domain.Enums;
using Yamb.Domain.Rules;
using Yamb.Presentation.Wpf.Lan;

namespace Yamb.Presentation.Wpf.ViewModels;

/// <summary>
/// Presentation state and game-service operations for the Game screen.
/// Rendering, dice animations and bot pacing remain in GameView.
/// </summary>
public sealed class GameViewModel : ObservableObject
{
    private readonly IGameService _gameService;
    private readonly IBotAdvisor _botAdvisor;
    private GameDto? _game;
    private bool _isBusy;
    private bool _gameOverHandled;

    public GameViewModel(
        IGameService gameService,
        IBotAdvisor botAdvisor,
        GameRuleset rules,
        Guid gameId,
        int localPlayerIndex,
        LanSession? lanSession)
    {
        _gameService = gameService;
        _botAdvisor = botAdvisor;
        Rules = rules;
        GameId = gameId;
        LocalPlayerIndex = localPlayerIndex;
        LanSession = lanSession;
    }

    public GameRuleset Rules { get; }
    public Guid GameId { get; }
    public int LocalPlayerIndex { get; }
    public LanSession? LanSession { get; }
    public bool IsLan => LanSession is not null;
    public Dictionary<(int PlayerIndex, Column Column, Row Row), int> AvailableMoves { get; } = new();

    public GameDto? Game
    {
        get => _game;
        private set
        {
            _game = value;
            OnPropertyChanged();
        }
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            _isBusy = value;
            OnPropertyChanged();
        }
    }

    public bool GameOverHandled
    {
        get => _gameOverHandled;
        set
        {
            _gameOverHandled = value;
            OnPropertyChanged();
        }
    }

    public int LanPollFailures { get; set; }
    public int HostDisconnectTicks { get; set; }

    public bool TryBeginBusy()
    {
        if (_isBusy) return false;
        IsBusy = true;
        return true;
    }

    public void EndBusy() => IsBusy = false;

    public bool IsLocalTurn(GameDto game)
    {
        if (game.Mode == GameMode.VersusComputer)
            return game.CurrentPlayerIndex == 0;
        if (IsLan)
            return game.CurrentPlayerIndex == LocalPlayerIndex;
        return true;
    }

    public bool IsWaitingForRemote(GameDto game)
    {
        if (game.Mode == GameMode.VersusComputer)
            return game.CurrentPlayerIndex == 1;
        if (IsLan)
            return game.CurrentPlayerIndex != LocalPlayerIndex;
        return false;
    }

    public bool IsBotTurn(GameDto game) =>
        game.Mode == GameMode.VersusComputer && game.CurrentPlayerIndex == 1;

    public bool CanRoll(GameDto game) =>
        game.RollNumber < Rules.MaxRollsPerTurn && !game.IsGameOver && IsLocalTurn(game);

    public string BotThinkingText()
    {
        string difficulty = Localization.Text(_botAdvisor.Difficulty switch
        {
            BotDifficulty.Normal => "L.Settings.BotNormal",
            BotDifficulty.Expert => "L.Settings.BotExpert",
            BotDifficulty.Master => "L.Settings.BotMaster",
            _ => "L.Settings.BotHard"
        });
        return Localization.Format("L.Game.BotThinkingDifficulty", difficulty);
    }

    public bool TryGetPreview(int playerIndex, Column column, Row row, out int score) =>
        AvailableMoves.TryGetValue((playerIndex, column, row), out score);

    public async Task<GameDto> RefreshGameAsync(GameDto? knownGame = null)
    {
        var game = knownGame ?? await _gameService.GetGameAsync(GameId);
        Game = game;
        AvailableMoves.Clear();
        if (!game.IsGameOver && game.RollNumber > 0 && IsLocalTurn(game))
        {
            var moves = await _gameService.GetAvailableMovesAsync(GameId, game.CurrentPlayerIndex);
            foreach (var move in moves)
            {
                AvailableMoves[(game.CurrentPlayerIndex, move.Column, move.Row)] = move.PreviewScore;
            }
        }
        return game;
    }

    public async Task<GameDto> GetGameAsync()
    {
        var game = await _gameService.GetGameAsync(GameId);
        Game = game;
        return game;
    }

    public async Task<GameDto> RollDiceAsync(int playerIndex)
    {
        var game = await _gameService.RollDiceAsync(GameId, playerIndex);
        Game = game;
        return game;
    }

    public async Task<GameDto> ToggleHoldAsync(int playerIndex, int dieIndex)
    {
        var game = await _gameService.ToggleHoldAsync(GameId, playerIndex, dieIndex);
        Game = game;
        return game;
    }

    public async Task<GameDto> AnnounceAsync(int playerIndex, Row row)
    {
        var game = await _gameService.AnnounceAsync(GameId, playerIndex, row);
        Game = game;
        return game;
    }

    public async Task<GameDto> WriteScoreAsync(int playerIndex, Column column, Row row)
    {
        var game = await _gameService.WriteScoreAsync(GameId, playerIndex, column, row);
        Game = game;
        return game;
    }

    public Task<IReadOnlyList<AvailableMoveDto>> GetAvailableMovesAsync(int playerIndex) =>
        _gameService.GetAvailableMovesAsync(GameId, playerIndex);

    public Task<IReadOnlyList<AvailableMoveDto>> GetAnnouncementCandidatesAsync(int playerIndex) =>
        _gameService.GetAnnouncementCandidatesAsync(GameId, playerIndex);

    public Task DeleteGameAsync() => _gameService.DeleteGameAsync(GameId);
}
