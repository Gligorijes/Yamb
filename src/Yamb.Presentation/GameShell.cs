using Yamb.Application.DTOs;
using Yamb.Application.Exceptions;
using Yamb.Application.Interfaces;
using Yamb.Application.Models;
using Yamb.Domain.Enums;
using Yamb.Domain.Exceptions;

namespace Yamb.Presentation;

public sealed class GameShell
{
    private readonly IGameService _gameService;
    private readonly ILeaderboardService _leaderboardService;
    private readonly IBotAdvisor _botAdvisor;

    public GameShell(
        IGameService gameService,
        ILeaderboardService leaderboardService,
        IBotAdvisor botAdvisor)
    {
        _gameService = gameService;
        _leaderboardService = leaderboardService;
        _botAdvisor = botAdvisor;
    }

    public async Task RunAsync()
    {
        Info("YAMB - the dice game of strategy and luck");
        while (true)
        {
            Console.WriteLine();
            Console.WriteLine("====== MAIN MENU ======");
            Console.WriteLine(" 1) New game");
            Console.WriteLine(" 2) Resume saved game");
            Console.WriteLine(" 3) Leaderboard");
            Console.WriteLine(" 4) Rules");
            Console.WriteLine(" 0) Quit");
            var choice = Prompt("> ");

            try
            {
                switch (choice)
                {
                    case "1": await StartGameFlowAsync(); break;
                    case "2": await ResumeGameFlowAsync(); break;
                    case "3": await ShowLeaderboardMenuAsync(); break;
                    case "4": ConsoleRenderer.RenderRules(); WaitForAnyKey(); break;
                    case null:
                    case "0":
                    case "q":
                        return;
                    default:
                        Info("Unknown option.");
                        break;
                }
            }
            catch (Exception ex) when (ex is DomainException or GameException)
            {
                Error(ex.Message);
            }
        }
    }

    private async Task StartGameFlowAsync()
    {
        Console.WriteLine("Mode: 1) Single player  2) Two players  3) Versus computer");
        var modeInput = Prompt("> ");
        var mode = modeInput switch
        {
            "2" => GameMode.TwoPlayer,
            "3" => GameMode.VersusComputer,
            _ => GameMode.SinglePlayer
        };

        if (mode == GameMode.VersusComputer)
        {
            Console.WriteLine("Bot difficulty: 1) Normal  2) Hard  3) Expert  4) Master  (default 2)");
            var difficultyInput = Prompt("> ");
            _botAdvisor.Difficulty = difficultyInput switch
            {
                "1" => BotDifficulty.Normal,
                "3" => BotDifficulty.Expert,
                "4" => BotDifficulty.Master,
                _ => BotDifficulty.Hard
            };
        }

        var playerCount = mode == GameMode.SinglePlayer ? 1 : 2;

        var names = new List<string>();
        for (int i = 1; i <= playerCount; i++)
        {
            bool bot = mode == GameMode.VersusComputer && i == playerCount;
            var name = Prompt(bot
                ? "Bot name (default 'Bot'): "
                : $"Player {i} name (default 'Player {i}'): ");
            string fallback = bot ? "Bot" : $"Player {i}";
            names.Add(string.IsNullOrWhiteSpace(name) ? fallback : name);
        }

        Console.WriteLine("Sheet: 1) Four  2) Five  3) Six  4) Seven  5) Eight  6) Nine  7) Ten  (default 4)");
        var variantInput = Prompt("> ");
        var variant = variantInput switch
        {
            "1" => SheetVariant.Four,
            "2" => SheetVariant.Five,
            "3" => SheetVariant.Six,
            "4" => SheetVariant.Seven,
            "5" => SheetVariant.Eight,
            "6" => SheetVariant.Nine,
            "7" => SheetVariant.Ten,
            _ => SheetVariant.Seven
        };
        if (!int.TryParse(variantInput, out _) &&
            Enum.TryParse<SheetVariant>(variantInput, true, out var parsedVariant))
        {
            variant = parsedVariant;
        }

        Console.WriteLine("Dice: 5 or 6 (default 6)");
        var diceInput = Prompt("> ");
        int diceCount = int.TryParse(diceInput, out int parsedDice) && parsedDice is 5 or 6
            ? parsedDice
            : 6;

        var game = await _gameService.StartGameAsync(
            new StartGameCommand(mode, names, variant, diceCount));
        Info($"Game started: {game.Id}");
        await PlayGameLoopAsync(game.Id);
    }

    private async Task ResumeGameFlowAsync()
    {
        var games = await _gameService.ListGamesAsync();
        if (games.Count == 0)
        {
            Info("No saved games found.");
            return;
        }

        Console.WriteLine();
        Console.WriteLine("Saved games:");
        for (int i = 0; i < games.Count; i++)
        {
            Console.WriteLine($" {i + 1,2}) {games[i].Mode,-12} {games[i].PlayerNames,-25} saved {games[i].SavedAt:yyyy-MM-dd HH:mm}");
        }

        var pick = Prompt("Game # (blank = cancel): ");
        if (!int.TryParse(pick, out int index) || index < 1 || index > games.Count) return;

        var game = await _gameService.GetGameAsync(games[index - 1].Id);
        await PlayGameLoopAsync(game.Id);
    }

    private async Task ShowLeaderboardMenuAsync()
    {
        Console.WriteLine("Columns: 4, 5, 6, 7, 8, 9, 10 (default 7)");
        var input = Prompt("> ");
        int columnCount = int.TryParse(input, out int parsed) && parsed is >= 4 and <= 10
            ? parsed
            : 7;
        await ShowLeaderboardAsync(columnCount);
    }

    private async Task ShowLeaderboardAsync(int columnCount, int count = 10)
    {
        var entries = await _leaderboardService.GetTopScoresAsync(columnCount, count);
        Console.WriteLine();
        Console.WriteLine($"TOP {entries.Count} SCORES - {columnCount} COLUMNS");
        if (entries.Count == 0)
        {
            Info($"No scores yet for {columnCount} columns - go set a score!");
            return;
        }
        foreach (var entry in entries)
        {
            Console.WriteLine($" {entry.Rank,3}. {entry.Participants,-20} {entry.Score,5}   {entry.AchievedAt:yyyy-MM-dd}");
        }
    }

    private async Task PlayGameLoopAsync(Guid gameId)
    {
        while (true)
        {
            var game = await _gameService.GetGameAsync(gameId);

            if (game.IsGameOver)
            {
                await RenderGameOverAsync(game);
                return;
            }

            ConsoleRenderer.Render(game);

            if (IsBotTurn(game))
            {
                Info($"{game.Players[game.CurrentPlayerIndex].Name} is thinking...");
                try
                {
                    await RunBotTurnAsync(gameId);
                }
                catch (Exception ex) when (ex is DomainException or GameException)
                {
                    Error(ex.Message);
                }
                continue;
            }

            var command = Prompt($"{game.Players[game.CurrentPlayerIndex].Name}> ");
            if (command is null) return;

            try
            {
                if (await HandleCommandAsync(gameId, game, command.Trim().ToLowerInvariant())) return;
            }
            catch (Exception ex) when (ex is DomainException or GameException)
            {
                Error(ex.Message);
            }
        }
    }

    private static bool IsBotTurn(GameDto game) =>
        game.Mode == GameMode.VersusComputer && game.CurrentPlayerIndex > 0;

    private async Task RunBotTurnAsync(Guid gameId)
    {
        // The advisor is shared with WPF; only orchestration lives here.
        for (int step = 0; step < 12; step++)
        {
            var game = await _gameService.GetGameAsync(gameId);
            if (game.IsGameOver || !IsBotTurn(game)) return;

            int playerIndex = game.CurrentPlayerIndex;
            var moves = await _gameService.GetAvailableMovesAsync(gameId, playerIndex);
            var candidates = await _gameService.GetAnnouncementCandidatesAsync(gameId, playerIndex);

            if (candidates.Count > 0)
            {
                var announcement = _botAdvisor.ChooseAnnouncement(game, moves, candidates);
                if (announcement.HasValue)
                {
                    await _gameService.AnnounceAsync(gameId, playerIndex, announcement.Value);
                    continue;
                }
            }

            if (game.RollNumber == 0)
            {
                await _gameService.RollDiceAsync(gameId, playerIndex);
                continue;
            }

            if (game.RollNumber >= game.MaxRollsPerTurn)
            {
                var finalMoves = await _gameService.GetAvailableMovesAsync(gameId, playerIndex);
                if (finalMoves.Count == 0 && game.Dice.Dice.Any(die => die.IsHeld))
                {
                    // Recover legacy games that ended up with no legal move.
                    for (int i = 0; i < game.Dice.Dice.Count; i++)
                        if (game.Dice.Dice[i].IsHeld)
                            await _gameService.ToggleHoldAsync(gameId, playerIndex, i);

                    game = await _gameService.GetGameAsync(gameId);
                    finalMoves = await _gameService.GetAvailableMovesAsync(gameId, playerIndex);
                }

                var finalChoice = _botAdvisor.ChooseMove(game, finalMoves);
                if (finalChoice is not null)
                    await _gameService.WriteScoreAsync(
                        gameId,
                        playerIndex,
                        finalChoice.Column,
                        finalChoice.Row);
                return;
            }

            foreach (int dieIndex in _botAdvisor.ChooseDiceToHold(game, moves))
                await _gameService.ToggleHoldAsync(gameId, playerIndex, dieIndex);

            game = await _gameService.GetGameAsync(gameId);
            moves = await _gameService.GetAvailableMovesAsync(gameId, playerIndex);
            if (_botAdvisor.ShouldFinishTurn(game, moves))
            {
                var choice = _botAdvisor.ChooseMove(game, moves);
                if (choice is not null)
                {
                    await _gameService.WriteScoreAsync(gameId, playerIndex, choice.Column, choice.Row);
                    return;
                }
            }

            await _gameService.RollDiceAsync(gameId, playerIndex);
        }
    }

    private async Task<bool> HandleCommandAsync(Guid gameId, GameDto game, string command)
    {
        if (command.Length == 0) return false;

        if (command is "r" or "roll")
        {
            await _gameService.RollDiceAsync(gameId, game.CurrentPlayerIndex);
            return false;
        }

        if (command is "w" or "write")
        {
            await WriteScoreFlowAsync(gameId, game);
            return false;
        }

        if (command is "a" or "announce")
        {
            await AnnounceFlowAsync(gameId, game);
            return false;
        }

        if (command is "?" or "help")
        {
            ConsoleRenderer.RenderRules(game);
            WaitForAnyKey();
            return false;
        }

        if (command is "q" or "quit" or "x" or "exit")
        {
            Info("Game saved. Returning to menu.");
            return true;
        }

        if ((command.StartsWith('h') || command.StartsWith("hold")) && command.Length > 1)
        {
            var numberPart = command.StartsWith("hold") ? command[4..] : command[1..];
            if (int.TryParse(numberPart.Trim(), out int dieIndex) && dieIndex >= 1 && dieIndex <= game.Dice.Dice.Count)
            {
                await _gameService.ToggleHoldAsync(gameId, game.CurrentPlayerIndex, dieIndex - 1);
                return false;
            }
            Error($"Hold expects a die number 1..{game.Dice.Dice.Count}, e.g. h3.");
            return false;
        }

        Error("Unknown command. Type ? for help.");
        return false;
    }

    private async Task WriteScoreFlowAsync(Guid gameId, GameDto game)
    {
        var moves = await _gameService.GetAvailableMovesAsync(gameId, game.CurrentPlayerIndex);
        if (moves.Count == 0)
        {
            Info("No writable cells - roll first.");
            return;
        }

        Console.WriteLine();
        Console.WriteLine("Writable cells:");
        for (int i = 0; i < moves.Count; i++)
        {
            Console.WriteLine($" {i + 1,2}) {ConsoleRenderer.ColumnLabel(moves[i].Column)} {ConsoleRenderer.RowLabel(moves[i].Row),-3} -> {moves[i].PreviewScore}");
        }

        var pick = Prompt("Cell # (blank = cancel): ");
        if (!int.TryParse(pick, out int index) || index < 1 || index > moves.Count) return;

        var move = moves[index - 1];
        await _gameService.WriteScoreAsync(gameId, game.CurrentPlayerIndex, move.Column, move.Row);
    }

    private async Task AnnounceFlowAsync(Guid gameId, GameDto game)
    {
        var candidates = await _gameService.GetAnnouncementCandidatesAsync(gameId, game.CurrentPlayerIndex);
        if (game.Phase != RollPhase.AfterFirstRoll || game.AnnouncedRow.HasValue || candidates.Count == 0)
        {
            Info("You can only announce right after the first roll of your turn.");
            return;
        }

        Console.WriteLine();
        Console.WriteLine("Announce a row (you must write it in column A this turn):");
        for (int i = 0; i < candidates.Count; i++)
        {
            Console.WriteLine($" {i + 1,2}) {ConsoleRenderer.RowLabel(candidates[i].Row)} -> {candidates[i].PreviewScore}");
        }

        var pick = Prompt("Row # (blank = cancel): ");
        if (!int.TryParse(pick, out int index) || index < 1 || index > candidates.Count) return;

        var row = candidates[index - 1].Row;
        await _gameService.AnnounceAsync(gameId, game.CurrentPlayerIndex, row);
        Info($"Announced {ConsoleRenderer.RowLabel(row)}. Good luck!");
    }

    private async Task RenderGameOverAsync(GameDto game)
    {
        ConsoleRenderer.SafeClear();
        Console.WriteLine("========== GAME OVER ==========");
        foreach (var player in game.Players)
        {
            Console.WriteLine($"  {player.Name}: {player.Scoresheet.FinalScore ?? 0} points");
        }

        var resultText = game.Result switch
        {
            GameResult.PlayerOneWins => $"{game.Players[0].Name} wins!",
            GameResult.PlayerTwoWins => $"{game.Players[1].Name} wins!",
            GameResult.Draw => "It's a draw!",
            _ => $"Final score: {game.Players[0].Scoresheet.FinalScore ?? 0} points"
        };
        Console.WriteLine($"  >>> {resultText} <<<");
        Console.WriteLine();

        await _gameService.DeleteGameAsync(game.Id);
        await ShowLeaderboardAsync(game.Columns.Count);
    }

    private static string? Prompt(string label)
    {
        Console.Write(label);
        return Console.ReadLine();
    }

    private static void WaitForAnyKey()
    {
        Console.WriteLine();
        Console.Write("Press Enter to continue...");
        Console.ReadLine();
    }

    private static void Info(string message)
    {
        Console.ForegroundColor = ConsoleColor.Cyan;
        Console.WriteLine(message);
        Console.ResetColor();
    }

    private static void Error(string message)
    {
        Console.ForegroundColor = ConsoleColor.Red;
        Console.WriteLine(message);
        Console.ResetColor();
    }
}
