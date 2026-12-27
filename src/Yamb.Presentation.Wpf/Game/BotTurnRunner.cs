using Yamb.Application.DTOs;
using Yamb.Application.Interfaces;
using Yamb.Domain.Enums;
using Yamb.Domain.Rules;

namespace Yamb.Presentation.Wpf;

/// <summary>
/// Runs the bot's turn loop (roll, hold, announce, write) with injectable delay
/// and UI side-effect delegates so it can be unit tested without WPF.
/// </summary>
public sealed class BotTurnRunner
{
    public const int InitialDelayMs = 420;
    public const int RollDelayMs = 480;
    public const int WriteDelayMs = 320;

    private const int BotPlayerIndex = 1;

    private readonly IGameService _service;
    private readonly IBotAdvisor _advisor;
    private readonly GameRuleset _rules;
    private readonly Guid _gameId;
    private readonly Func<DiceSetDto, Task> _animateRoll;
    private readonly Func<GameDto?, Task> _refresh;
    private readonly Action<Column, Row> _pulseCell;
    private readonly Action _onScore;
    private readonly Action _onNoMove;
    private readonly Func<TimeSpan, CancellationToken, Task> _delay;

    public BotTurnRunner(
        IGameService service,
        IBotAdvisor advisor,
        GameRuleset rules,
        Guid gameId,
        Func<DiceSetDto, Task> animateRoll,
        Func<GameDto?, Task> refresh,
        Action<Column, Row> pulseCell,
        Action onScore,
        Action onNoMove,
        Func<TimeSpan, CancellationToken, Task>? delay = null)
    {
        _service = service;
        _advisor = advisor;
        _rules = rules;
        _gameId = gameId;
        _animateRoll = animateRoll;
        _refresh = refresh;
        _pulseCell = pulseCell;
        _onScore = onScore;
        _onNoMove = onNoMove;
        _delay = delay ?? Task.Delay;
    }

    public bool IsRunning { get; private set; }

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        if (IsRunning || cancellationToken.IsCancellationRequested) return;
        IsRunning = true;
        try
        {
            await RunCoreAsync(cancellationToken);
        }
        finally
        {
            IsRunning = false;
        }
    }

    private async Task RunCoreAsync(CancellationToken ct)
    {
        await _delay(TimeSpan.FromMilliseconds(InitialDelayMs), ct);

        while (!ct.IsCancellationRequested)
        {
            var game = await _service.GetGameAsync(_gameId);
            if (game.IsGameOver || !GameSession.IsBotTurn(game)) break;

            if (game.RollNumber == 0)
            {
                var rolled = await _service.RollDiceAsync(_gameId, BotPlayerIndex);
                await _animateRoll(rolled.Dice);
                await _refresh(rolled);
                await TryAnnounceAsync(rolled, ct);
                await _delay(TimeSpan.FromMilliseconds(RollDelayMs), ct);
                continue;
            }

            if (game.RollNumber < _rules.MaxRollsPerTurn)
            {
                var moves = await _service.GetAvailableMovesAsync(_gameId, BotPlayerIndex);
                bool finishNow = await Task.Run(
                    () => _advisor.ShouldFinishTurn(game, moves),
                    ct);
                if (finishNow)
                {
                    var early = await Task.Run(
                        () => _advisor.ChooseMove(game, moves),
                        ct);
                    if (early is not null)
                    {
                        await _service.WriteScoreAsync(_gameId, BotPlayerIndex, early.Column, early.Row);
                        _onScore();
                        await _refresh(null);
                        _pulseCell(early.Column, early.Row);
                        await _delay(TimeSpan.FromMilliseconds(WriteDelayMs), ct);
                        continue;
                    }
                }

                var diceToToggle = await Task.Run(
                    () => _advisor.ChooseDiceToHold(game, moves),
                    ct);
                foreach (int dieIndex in diceToToggle)
                    await _service.ToggleHoldAsync(_gameId, BotPlayerIndex, dieIndex);

                var rolled = await _service.RollDiceAsync(_gameId, BotPlayerIndex);
                await _animateRoll(rolled.Dice);
                await _refresh(rolled);
                await _delay(TimeSpan.FromMilliseconds(RollDelayMs), ct);
                continue;
            }

            var finalMoves = await _service.GetAvailableMovesAsync(_gameId, BotPlayerIndex);
            if (finalMoves.Count == 0 && game.Dice.Dice.Any(die => die.IsHeld))
            {
                // A legacy save can reach the final roll with held dice and
                // only the Hand column open. Release holds to reopen it.
                for (int i = 0; i < game.Dice.Dice.Count; i++)
                    if (game.Dice.Dice[i].IsHeld)
                        await _service.ToggleHoldAsync(_gameId, BotPlayerIndex, i);

                game = await _service.GetGameAsync(_gameId);
                await _refresh(game);
                finalMoves = await _service.GetAvailableMovesAsync(_gameId, BotPlayerIndex);
            }

            var best = await Task.Run(
                () => _advisor.ChooseMove(game, finalMoves),
                ct);
            if (best is null)
            {
                _onNoMove();
                break;
            }

            await _service.WriteScoreAsync(_gameId, BotPlayerIndex, best.Column, best.Row);
            _onScore();
            await _refresh(null);
            await _delay(TimeSpan.FromMilliseconds(WriteDelayMs), ct);
        }
    }

    private async Task TryAnnounceAsync(GameDto game, CancellationToken ct)
    {
        if (game.AnnouncedRow.HasValue || game.RollNumber == 0) return;

        var moves = await _service.GetAvailableMovesAsync(_gameId, BotPlayerIndex);
        var candidates = await _service.GetAnnouncementCandidatesAsync(_gameId, BotPlayerIndex);
        var row = await Task.Run(
            () => _advisor.ChooseAnnouncement(game, moves, candidates),
            ct);
        if (!row.HasValue) return;

        await _service.AnnounceAsync(_gameId, BotPlayerIndex, row.Value);
        await _refresh(null);
    }
}
