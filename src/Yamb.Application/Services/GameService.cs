using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Yamb.Application.DTOs;
using Yamb.Application.Exceptions;
using Yamb.Application.Interfaces;
using Yamb.Application.Models;
using Yamb.Domain.Aggregates;
using Yamb.Domain.Enums;
using Yamb.Domain.Exceptions;
using Yamb.Domain.Rules;
using Yamb.Domain.Services;

namespace Yamb.Application.Services;

public sealed class GameService : IGameService
{
    private readonly IGameRepository _gameRepository;
    private readonly ILeaderboardService _leaderboardService;
    private readonly IAnalyticsService _analytics;
    private readonly IBotExperienceStore _experience;
    private readonly GameRuleset _ruleset;
    private readonly ILogger<GameService> _logger;
    private readonly IDomainEventPublisher _publisher;
    private readonly IGameHistoryRepository _history;
    private readonly IAchievementsService _achievements;
    private readonly Random? _random;
    private readonly KeyedAsyncLock _gameLocks = new();

    public GameService(
        IGameRepository gameRepository,
        ILeaderboardService leaderboardService,
        IAnalyticsService analytics,
        GameRuleset ruleset,
        IBotExperienceStore? experience = null,
        ILogger<GameService>? logger = null,
        IDomainEventPublisher? publisher = null,
        Random? random = null,
        IGameHistoryRepository? history = null,
        IAchievementsService? achievements = null)
    {
        _gameRepository = gameRepository;
        _leaderboardService = leaderboardService;
        _analytics = analytics;
        _experience = experience ?? NullBotExperienceStore.Instance;
        _ruleset = ruleset;
        _logger = logger ?? NullLogger<GameService>.Instance;
        _publisher = publisher ?? NoOpDomainEventPublisher.Instance;
        _random = random;
        _history = history ?? new NullGameHistoryRepository();
        _achievements = achievements ?? NullAchievementsService.Instance;
    }

    public async Task<GameDto> StartGameAsync(StartGameCommand command)
    {
        if (command.PlayerNames is null || command.PlayerNames.Count == 0)
            throw new GameException("At least one player name is required.", GameErrorCode.InvalidRequest);
        if (command.PlayerNames.Any(string.IsNullOrWhiteSpace))
            throw new GameException("Player names cannot be empty.", GameErrorCode.InvalidRequest);

        var normalizedNames = command.PlayerNames
            .Select(name => Player.NormalizeName(name))
            .ToList();
        if (normalizedNames.Distinct(StringComparer.OrdinalIgnoreCase).Count() != normalizedNames.Count)
            throw new GameException("Player names must be unique.", GameErrorCode.InvalidRequest);

        var columns = SheetDefinitions.GetColumns(command.Variant);
        var diceCount = Math.Clamp(command.DiceCount, 5, 6);
        var ruleset = _ruleset with
        {
            DiceCount = diceCount,
            ScoringDiceCount = Math.Min(_ruleset.ScoringDiceCount, diceCount)
        };
        var players = normalizedNames
            .Select(name => new Player(name, ruleset, columns))
            .ToList();
        var game = new YambGame(
            command.Mode,
            players,
            ruleset,
            _random,
            columns: columns,
            botDifficulty: (int)command.BotDifficulty);

        await _gameRepository.SaveAsync(game);
        try
        {
            await _analytics.TrackGameStartedAsync(command.Mode);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not track game start for {GameId}.", game.Id);
        }

        return ToDto(game);
    }

    public async Task<GameDto> GetGameAsync(Guid gameId)
    {
        var game = await LoadGameAsync(gameId);
        IReadOnlyList<AchievementDto> unlocked = Array.Empty<AchievementDto>();
        if (game.IsGameOver && !game.CompletionRecorded)
        {
            using var lease = await _gameLocks.AcquireAsync(gameId);
            game = await LoadGameAsync(gameId);
            if (game.IsGameOver && !game.CompletionRecorded)
                unlocked = await HandleCompletedGameAsync(game);
        }

        return ToDto(game, unlocked);
    }

    public Task<IReadOnlyList<GameSummaryDto>> ListGamesAsync() => _gameRepository.ListSummariesAsync();

    public async Task DeleteGameAsync(Guid gameId)
    {
        using var lease = await _gameLocks.AcquireAsync(gameId);
        await _gameRepository.DeleteAsync(gameId);
    }

    public async Task<GameDto> RollDiceAsync(Guid gameId, int playerIndex)
    {
        using var lease = await _gameLocks.AcquireAsync(gameId);
        var game = await LoadGameAsync(gameId);
        EnsureActingPlayer(game, playerIndex);

        game.Roll();

        await _gameRepository.SaveAsync(game);
        await PublishEventsAsync(game);

        return ToDto(game);
    }

    public async Task<GameDto> ToggleHoldAsync(Guid gameId, int playerIndex, int dieIndex)
    {
        using var lease = await _gameLocks.AcquireAsync(gameId);
        var game = await LoadGameAsync(gameId);
        EnsureActingPlayer(game, playerIndex);
        game.ToggleHold(dieIndex);
        await _gameRepository.SaveAsync(game);
        await PublishEventsAsync(game);
        return ToDto(game);
    }

    public async Task<GameDto> AnnounceAsync(Guid gameId, int playerIndex, Row row)
    {
        using var lease = await _gameLocks.AcquireAsync(gameId);
        var game = await LoadGameAsync(gameId);
        EnsureActingPlayer(game, playerIndex);
        game.Announce(row);
        await _gameRepository.SaveAsync(game);
        await PublishEventsAsync(game);
        return ToDto(game);
    }

    public async Task<GameDto> WriteScoreAsync(Guid gameId, int playerIndex, Column column, Row row)
    {
        using var lease = await _gameLocks.AcquireAsync(gameId);
        var game = await LoadGameAsync(gameId);
        EnsureActingPlayer(game, playerIndex);

        var player = game.Players[playerIndex];
        game.WriteScore(column, row);

        var score = player.Scoresheet.GetCell(column, row) ?? 0;
        // Save first: telemetry must never consume a player's move.
        await _gameRepository.SaveAsync(game);
        try
        {
            await _analytics.TrackColumnUsageAsync(column, row, score);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not track column usage for game {GameId}.", game.Id);
        }
        await PublishEventsAsync(game);
        var unlocked = await HandleCompletedGameAsync(game);
        return ToDto(game, unlocked);
    }

    private async Task PublishEventsAsync(YambGame game)
    {
        var events = game.DomainEvents;
        if (events.Count == 0) return;

        try
        {
            await _publisher.PublishAsync(events);
        }
        catch (Exception ex)
        {
            // Telemetry must never prevent a successfully saved move.
            _logger.LogWarning(ex, "Could not publish domain events for game {GameId}.", game.Id);
        }
        finally
        {
            game.ClearDomainEvents();
        }
    }

    private async Task<IReadOnlyList<AchievementDto>> HandleCompletedGameAsync(YambGame game)
    {
        IReadOnlyList<AchievementDto> newlyUnlocked = Array.Empty<AchievementDto>();
        if (!game.IsGameOver || game.CompletionRecorded) return newlyUnlocked;

        // Completion is retried on later loads until both the leaderboard and the
        // local history are durable. Both writes are idempotent per game id.
        try
        {
            var finalScores = game.Players
                .Select(p => new PlayerScoreDto(p.Name, p.Scoresheet.FinalScore ?? 0))
                .ToList();

            var leaderboardScores = game.Mode == GameMode.VersusComputer
                ? finalScores.Take(1).ToList()
                : finalScores;

            int columnCount = game.Columns.Count;
            bool leaderboardComplete = true;
            bool highScore = false;
            foreach (var player in leaderboardScores)
            {
                try
                {
                    if (await _leaderboardService.SubmitScoreAsync(
                            game.Id,
                            player.Name,
                            player.Score,
                            columnCount,
                            game.Rules.DiceCount,
                            game.Mode))
                        highScore = true;
                }
                catch (Exception ex)
                {
                    leaderboardComplete = false;
                    _logger.LogWarning(ex, "Could not submit leaderboard score for game {GameId}.", game.Id);
                }
            }

            bool historyRecorded = true;
            try
            {
                await _history.RecordAsync(new GameHistoryEntry(
                    game.Id,
                    game.Mode,
                    columnCount,
                    game.Rules.DiceCount,
                    DateTime.UtcNow,
                    finalScores));
            }
            catch (Exception ex)
            {
                historyRecorded = false;
                _logger.LogWarning(ex, "Could not record game history for {GameId}.", game.Id);
            }

            if (!leaderboardComplete || !historyRecorded) return newlyUnlocked;

            try
            {
                newlyUnlocked = await _achievements.EvaluateGameCompletedAsync(
                    BuildAchievementContext(game, finalScores));
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Could not evaluate achievements for game {GameId}.", game.Id);
            }

            game.MarkCompletionRecorded();
            try
            {
                await _gameRepository.SaveAsync(game);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Could not save completion state for game {GameId}.", game.Id);
            }

            try { await _analytics.TrackGameCompletedAsync(game.Mode, finalScores); }
            catch (Exception ex) { _logger.LogWarning(ex, "Could not track completion for game {GameId}.", game.Id); }

            if (highScore)
            {
                try
                {
                    var bestScore = leaderboardScores.Max(s => s.Score);
                    await _analytics.TrackHighScoreAchievedAsync(
                        bestScore, string.Join(", ", leaderboardScores.Select(s => s.Name)));
                }
                catch (Exception ex) { _logger.LogWarning(ex, "Could not track high score for game {GameId}.", game.Id); }
            }

            if (game.Mode == GameMode.VersusComputer && game.Players.Count > 1)
            {
                try
                {
                    int human = game.Players[0].Scoresheet.FinalScore ?? 0;
                    int bot = game.Players[1].Scoresheet.FinalScore ?? 0;
                    double outcome = bot > human ? 0.2 : bot < human ? -0.2 : 0;
                    double reward = Math.Clamp((bot - human) / 120.0 + outcome, -1, 1);
                    await _experience.CompleteGameAsync(game.Id, reward);
                }
                catch (Exception ex) { _logger.LogWarning(ex, "Could not complete bot experience for game {GameId}.", game.Id); }
            }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("COMPLETION FAIL: " + ex);
            _logger.LogWarning(ex, "Could not finalize completed game {GameId}.", game.Id);
        }

        return newlyUnlocked;
    }

    private static GameAchievementContext BuildAchievementContext(
        YambGame game,
        IReadOnlyList<PlayerScoreDto> finalScores)
    {
        bool anyYamb = false;
        bool handYamb = false;
        bool upperBonus = false;
        bool maxMinBonus = false;
        bool anyStraight = false;

        foreach (var player in game.Players)
        {
            var sheet = player.Scoresheet;
            foreach (var column in game.Columns)
            {
                if (sheet.GetCell(column, Row.Yamb) is > 0)
                {
                    anyYamb = true;
                    if (column == Column.Hand) handYamb = true;
                }

                if (sheet.GetCell(column, Row.Straight) is > 0)
                    anyStraight = true;

                if ((sheet.GetBonus(column, BonusType.NumbersBonus) ?? 0) >=
                    game.Rules.NumbersBonusThreshold + game.Rules.NumbersBonusAmount)
                    upperBonus = true;

                if ((sheet.GetBonus(column, BonusType.MaxMinBonus) ?? 0) > 0)
                    maxMinBonus = true;
            }
        }

        bool humanWonVersusBot = false;
        if (game.Mode == GameMode.VersusComputer && finalScores.Count >= 2)
            humanWonVersusBot = finalScores[0].Score > finalScores[1].Score;

        var difficulty = Enum.IsDefined(typeof(BotDifficulty), game.BotDifficulty)
            ? (BotDifficulty)game.BotDifficulty
            : BotDifficulty.Hard;

        return new GameAchievementContext(
            game.Id,
            game.Mode,
            game.Columns.Count,
            game.Rules.DiceCount,
            difficulty,
            game.Players.Count,
            humanWonVersusBot,
            anyYamb,
            handYamb,
            upperBonus,
            maxMinBonus,
            anyStraight);
    }
    public async Task<IReadOnlyList<AvailableMoveDto>> GetAvailableMovesAsync(Guid gameId, int playerIndex)
    {
        var game = await LoadGameAsync(gameId);
        EnsureActingPlayer(game, playerIndex);

        var moves = new List<AvailableMoveDto>();
        if (game.RollNumber == 0) return moves;

        if (game.AnnouncedRow is not null)
        {
            moves.Add(new AvailableMoveDto(
                Column.Announcement, game.AnnouncedRow.Value, game.PreviewScore(game.AnnouncedRow.Value)));
            return moves;
        }

        var context = new TurnContext(
            game.Phase,
            null,
            game.AllDiceThrownThisRoll,
            game.DirectedRow,
            game.ObligatoryUnlocked);
        foreach (Column column in game.Columns)
        {
            var cells = game.CurrentPlayer.Scoresheet.GetColumnCells(column);
            foreach (var row in ColumnValidator.GetAvailableRows(column, cells, context))
            {
                int previewScore = game.PreviewScore(row);
                if (column == Column.Maximum)
                {
                    int max = game.GetMaximumScore(row);
                    // Maximum column: write the maximum when achieved, otherwise allow 0 (scratch)
                    // so the game cannot deadlock.
                    moves.Add(new AvailableMoveDto(column, row, previewScore == max ? previewScore : 0));
                }
                else
                {
                    moves.Add(new AvailableMoveDto(column, row, previewScore));
                }
            }
        }

        return moves;
    }

    public async Task<IReadOnlyList<AvailableMoveDto>> GetAnnouncementCandidatesAsync(
        Guid gameId,
        int playerIndex)
    {
        var game = await LoadGameAsync(gameId);
        EnsureActingPlayer(game, playerIndex);

        if (game.Phase != RollPhase.AfterFirstRoll || game.AnnouncedRow.HasValue ||
            !game.Columns.Contains(Column.Announcement))
            return Array.Empty<AvailableMoveDto>();

        var cells = game.CurrentPlayer.Scoresheet.GetColumnCells(Column.Announcement);
        return Enum.GetValues<Row>()
            .Where(row => !cells.TryGetValue(row, out var value) || !value.HasValue)
            .Select(row => new AvailableMoveDto(Column.Announcement, row, game.PreviewScore(row)))
            .ToList();
    }

    public async Task<int> PreviewScoreAsync(Guid gameId, int playerIndex, Row row)
    {
        var game = await LoadGameAsync(gameId);
        EnsureActingPlayer(game, playerIndex);
        return game.PreviewScore(row);
    }

    public async Task<string> ExportSavedGamesAsync()
    {
        var games = await _gameRepository.ListAllAsync();
        var backup = new SavedGamesBackup
        {
            FormatVersion = SavedGamesBackup.CurrentFormatVersion,
            ExportedAtUtc = DateTime.UtcNow,
            Games = games.Select(game => game.ToSnapshot()).ToList()
        };
        return JsonSerializer.Serialize(backup);
    }

    public async Task<int> ImportSavedGamesAsync(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
            throw new GameException("Backup file is empty.", GameErrorCode.InvalidRequest);

        SavedGamesBackup? backup;
        try
        {
            backup = JsonSerializer.Deserialize<SavedGamesBackup>(json);
        }
        catch (JsonException ex)
        {
            throw new GameException("Backup file is not valid JSON.", ex, GameErrorCode.InvalidRequest);
        }

        if (backup?.Games is null)
            throw new GameException("Backup file does not contain any saved games.", GameErrorCode.InvalidRequest);
        if (backup.FormatVersion != SavedGamesBackup.CurrentFormatVersion)
            throw new GameException(
                $"Unsupported backup format version {backup.FormatVersion}.",
                GameErrorCode.InvalidRequest);

        int imported = 0;
        foreach (var snapshot in backup.Games)
        {
            if (snapshot is null)
                throw new GameException("Backup contains an empty saved game.", GameErrorCode.InvalidRequest);

            YambGame game;
            try
            {
                game = YambGame.FromSnapshot(snapshot, _ruleset);
            }
            catch (Exception ex) when (ex is DomainException or ArgumentException or InvalidOperationException)
            {
                throw new GameException("Backup contains a damaged saved game.", ex, GameErrorCode.InvalidRequest);
            }

            await _gameRepository.SaveAsync(game);
            imported++;
        }

        return imported;
    }

    private async Task<YambGame> LoadGameAsync(Guid gameId)
    {
        var game = await _gameRepository.GetByIdAsync(gameId);
        return game ?? throw new GameNotFoundException(gameId);
    }

    private static void EnsureActingPlayer(YambGame game, int playerIndex)
    {
        if (playerIndex < 0 || playerIndex >= game.Players.Count)
            throw new GameException($"Invalid player index {playerIndex}.", GameErrorCode.InvalidRequest);
        if (playerIndex != game.CurrentPlayerIndex)
            throw new GameException($"It is {game.CurrentPlayer.Name}'s turn.", GameErrorCode.InvalidState);
    }

    private static GameDto ToDto(YambGame game, IReadOnlyList<AchievementDto>? unlocked = null) => new(
        game.Id,
        game.Mode,
        game.Columns,
        game.Players.Select(p => new PlayerDto(p.Name, ToSheetDto(p.Scoresheet))).ToList(),
        game.CurrentPlayerIndex,
        new DiceSetDto(game.CurrentDice.Dice.Select(d => new DieDto(d.Value, d.IsHeld)).ToList()),
        game.RollNumber,
        game.AnnouncedRow,
        game.AllDiceThrownThisRoll,
        game.IsGameOver,
        game.GetResult())
    {
        Phase = game.Phase,
        MaxRollsPerTurn = game.Rules.MaxRollsPerTurn,
        ScoringDiceCount = game.Rules.ScoringDiceCount,
        DirectedRow = game.DirectedRow,
        ObligatoryUnlocked = game.ObligatoryUnlocked,
        LastAnnouncementRow = game.LastAnnouncementRow,
        LastAnnouncementPlayerIndex = game.LastAnnouncementPlayerIndex,
        BotDifficulty = Enum.IsDefined(typeof(BotDifficulty), game.BotDifficulty)
            ? (BotDifficulty)game.BotDifficulty
            : BotDifficulty.Hard,
        CompletionRecorded = game.CompletionRecorded,
        UnlockedAchievements = unlocked ?? Array.Empty<AchievementDto>()
    };

    private static ScoresheetDto ToSheetDto(Scoresheet sheet)
    {
        var cells = sheet.GetAllCells();
        var bonuses = sheet.Columns.ToDictionary(
            column => column,
            column => new BonusesDto(
                sheet.GetBonus(column, BonusType.NumbersBonus),
                sheet.GetBonus(column, BonusType.MaxMinBonus),
                sheet.GetBonus(column, BonusType.CombinationsBonus)));
        var rowTotals = Enum.GetValues<Row>().ToDictionary(row => row, sheet.GetRowTotal);
        var bonusTotals = new BonusesDto(
            sheet.GetBonusTotal(BonusType.NumbersBonus),
            sheet.GetBonusTotal(BonusType.MaxMinBonus),
            sheet.GetBonusTotal(BonusType.CombinationsBonus));
        var columnTotals = sheet.Columns.ToDictionary(column => column, sheet.GetColumnTotal);
        return new ScoresheetDto(
            cells,
            bonuses,
            rowTotals,
            bonusTotals,
            columnTotals,
            sheet.CurrentScore,
            sheet.FilledCellCount,
            sheet.TotalCellCount,
            sheet.FinalScore);
    }

    /// <summary>
    /// Serializes mutations per game while allowing independent games to proceed
    /// concurrently. Entries are removed as soon as the last waiter/owner leaves.
    /// </summary>
    private sealed class KeyedAsyncLock
    {
        private readonly object _sync = new();
        private readonly Dictionary<Guid, Entry> _entries = new();

        public async Task<IDisposable> AcquireAsync(Guid key)
        {
            Entry entry;
            lock (_sync)
            {
                if (!_entries.TryGetValue(key, out entry!))
                {
                    entry = new Entry();
                    _entries[key] = entry;
                }

                entry.References++;
            }

            try
            {
                await entry.Gate.WaitAsync();
            }
            catch
            {
                ReleaseReference(key, entry);
                throw;
            }

            return new Releaser(this, key, entry);
        }

        private void ReleaseReference(Guid key, Entry entry)
        {
            bool dispose = false;
            lock (_sync)
            {
                entry.References--;
                if (entry.References == 0 &&
                    _entries.TryGetValue(key, out var existing) &&
                    ReferenceEquals(existing, entry))
                {
                    _entries.Remove(key);
                    dispose = true;
                }
            }

            if (dispose) entry.Gate.Dispose();
        }

        private sealed class Entry
        {
            public SemaphoreSlim Gate { get; } = new(1, 1);
            public int References { get; set; }
        }

        private sealed class Releaser(KeyedAsyncLock owner, Guid key, Entry entry) : IDisposable
        {
            private int _disposed;

            public void Dispose()
            {
                if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
                entry.Gate.Release();
                owner.ReleaseReference(key, entry);
            }
        }
    }
}

