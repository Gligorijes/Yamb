using System.IO;
using System.Net.Sockets;
using FluentAssertions;
using Xunit;
using Yamb.Application.DTOs;
using Yamb.Application.Interfaces;
using Yamb.Application.Models;
using Yamb.Domain.Enums;
using Yamb.Domain.Rules;
using Yamb.Presentation.Wpf;
using Yamb.Presentation.Wpf.Lan;

namespace Yamb.Presentation.Wpf.Tests;

internal static class TestGameFactory
{
    public static GameDto Create(
        Guid? id = null,
        GameMode mode = GameMode.TwoPlayer,
        int currentPlayer = 0,
        int roll = 0,
        bool isGameOver = false,
        int players = 2,
        int columns = 7,
        IReadOnlyList<DieDto>? dice = null,
        Row? announced = null,
        GameResult result = GameResult.InProgress)
    {
        var cols = Enum.GetValues<Column>().Take(columns).ToList();
        var playerDtos = Enumerable.Range(0, players)
            .Select(i => new PlayerDto($"P{i}", new ScoresheetDto(
                new Dictionary<Column, IReadOnlyDictionary<Row, int?>>(),
                new Dictionary<Column, BonusesDto>(),
                new Dictionary<Row, int?>(),
                new BonusesDto(null, null, null),
                new Dictionary<Column, int>(),
                0, 0, 91, isGameOver ? 100 * (i + 1) : null)))
            .ToList();
        return new GameDto(
            id ?? Guid.NewGuid(),
            mode,
            cols,
            playerDtos,
            currentPlayer,
            new DiceSetDto(dice ?? Enumerable.Repeat(new DieDto(1, false), 6).ToList()),
            roll,
            announced,
            false,
            isGameOver,
            result);
    }
}

internal sealed class ScriptedGameService : IGameService
{
    private readonly Dictionary<Guid, GameDto> _games = new();

    public List<string> Calls { get; } = new();
    public GameDto? Current { get; set; }
    public IReadOnlyList<AvailableMoveDto> AvailableMoves { get; set; } = Array.Empty<AvailableMoveDto>();
    public IReadOnlyList<AvailableMoveDto> AnnouncementCandidates { get; set; } = Array.Empty<AvailableMoveDto>();
    public Func<Guid, GameDto>? GetGameOverride { get; set; }
    public Func<Guid, Task<GameDto>>? StartGameOverride { get; set; }
    public IReadOnlyList<int> HeldToToggle { get; set; } = Array.Empty<int>();
    public bool WritesEndTurn { get; set; } = true;

    public void SetGame(GameDto game) => _games[game.Id] = game;

    public Task<GameDto> StartGameAsync(StartGameCommand command)
    {
        Calls.Add("start");
        if (StartGameOverride is not null) return StartGameOverride(Guid.Empty);
        var fresh = TestGameFactory.Create(mode: GameMode.Lan, currentPlayer: 0, roll: 0);
        _games[fresh.Id] = fresh;
        return Task.FromResult(fresh);
    }

    public Task<GameDto> GetGameAsync(Guid gameId)
    {
        Calls.Add("get");
        if (GetGameOverride is not null) return Task.FromResult(GetGameOverride(gameId));
        return Task.FromResult(Current ?? _games[gameId]);
    }

    public Task<IReadOnlyList<GameSummaryDto>> ListGamesAsync() =>
        Task.FromResult<IReadOnlyList<GameSummaryDto>>(Array.Empty<GameSummaryDto>());

    public Task DeleteGameAsync(Guid gameId)
    {
        Calls.Add("delete");
        _games.Remove(gameId);
        return Task.CompletedTask;
    }

    public Task<GameDto> RollDiceAsync(Guid gameId, int playerIndex)
    {
        Calls.Add("roll");
        var game = Current!;
        Current = game with { RollNumber = game.RollNumber + 1 };
        return Task.FromResult(Current);
    }

    public Task<GameDto> ToggleHoldAsync(Guid gameId, int playerIndex, int dieIndex)
    {
        Calls.Add($"hold:{dieIndex}");
        var game = Current!;
        var dice = game.Dice.Dice.ToList();
        var die = dice[dieIndex];
        dice[dieIndex] = die with { IsHeld = !die.IsHeld };
        Current = game with { Dice = new DiceSetDto(dice) };
        return Task.FromResult(Current);
    }

    public Task<GameDto> AnnounceAsync(Guid gameId, int playerIndex, Row row)
    {
        Calls.Add($"announce:{row}");
        Current = Current! with { AnnouncedRow = row };
        return Task.FromResult(Current);
    }

    public Task<GameDto> WriteScoreAsync(Guid gameId, int playerIndex, Column column, Row row)
    {
        Calls.Add($"write:{column}:{row}");
        var game = Current!;
        Current = WritesEndTurn
            ? game with { CurrentPlayerIndex = 0, RollNumber = 0 }
            : game;
        return Task.FromResult(Current);
    }

    public Task<IReadOnlyList<AvailableMoveDto>> GetAvailableMovesAsync(Guid gameId, int playerIndex)
    {
        Calls.Add("moves");
        return Task.FromResult(AvailableMoves);
    }

    public Task<IReadOnlyList<AvailableMoveDto>> GetAnnouncementCandidatesAsync(Guid gameId, int playerIndex)
    {
        Calls.Add("candidates");
        return Task.FromResult(AnnouncementCandidates);
    }

    public Task<int> PreviewScoreAsync(Guid gameId, int playerIndex, Row row) =>
        Task.FromResult(0);

    public Task<string> ExportSavedGamesAsync() => Task.FromResult("{}");

    public Task<int> ImportSavedGamesAsync(string json) => Task.FromResult(0);
}

internal sealed class ScriptedBotAdvisor : IBotAdvisor
{
    public BotDifficulty Difficulty { get; set; } = BotDifficulty.Hard;
    public Func<GameDto, IReadOnlyList<AvailableMoveDto>, AvailableMoveDto?>? MoveSelector { get; set; }
    public Func<GameDto, IReadOnlyList<AvailableMoveDto>, IReadOnlyList<int>>? HoldSelector { get; set; }
    public Func<GameDto, IReadOnlyList<AvailableMoveDto>, bool>? FinishSelector { get; set; }
    public Func<GameDto, IReadOnlyList<AvailableMoveDto>, IReadOnlyList<AvailableMoveDto>, Row?>? AnnouncementSelector { get; set; }

    public AvailableMoveDto? ChooseMove(GameDto game, IReadOnlyList<AvailableMoveDto> moves) =>
        MoveSelector is not null ? MoveSelector(game, moves) : moves.FirstOrDefault();

    public IReadOnlyList<int> ChooseDiceToHold(GameDto game, IReadOnlyList<AvailableMoveDto> moves) =>
        HoldSelector?.Invoke(game, moves) ?? Array.Empty<int>();

    public bool ShouldFinishTurn(GameDto game, IReadOnlyList<AvailableMoveDto> moves) =>
        FinishSelector?.Invoke(game, moves) ?? false;

    public Row? ChooseAnnouncement(GameDto game, IReadOnlyList<AvailableMoveDto> moves, IReadOnlyList<AvailableMoveDto> candidates) =>
        AnnouncementSelector?.Invoke(game, moves, candidates);
}

internal sealed class ManualPollTimer : ILanPollTimer
{
    public event Func<Task>? Tick;
    public int StartCount { get; private set; }
    public int StopCount { get; private set; }

    public void Start() => StartCount++;
    public void Stop() => StopCount++;

    public async Task RaiseAsync()
    {
        if (Tick is { } handler) await handler();
    }
}

internal sealed class ImmediateUiDispatcher : IUiDispatcher
{
    public void Post(Action action) => action();
}

internal sealed class FakeRemoteGameService : ILanRemoteService
{
    public List<string> Calls { get; } = new();
    public Queue<Exception?> GetCurrentGameIdFailures { get; } = new();
    public Queue<Exception?> PingFailures { get; } = new();
    public Exception? RematchFailure { get; set; }
    public Guid CurrentGameId { get; set; }
    public Func<Guid, Task<GameDto>>? GetGameHandler { get; set; }

    private T NextResult<T>(Queue<Exception?> failures, T value, string name)
    {
        Calls.Add(name);
        Exception? failure = failures.Count > 0 ? failures.Dequeue() : null;
        if (failure is not null) throw failure;
        return value;
    }

    public Task<Guid> GetCurrentGameIdAsync() =>
        Task.FromResult(NextResult(GetCurrentGameIdFailures, CurrentGameId, "currentId"));

    public Task<GameDto> GetCurrentGameAsync() =>
        Task.FromResult(TestGameFactory.Create(CurrentGameId));

    public Task PingAsync()
    {
        NextResult(PingFailures, true, "ping");
        return Task.CompletedTask;
    }

    public Task RequestRematchAsync(Guid gameId)
    {
        Calls.Add($"rematch:{gameId}");
        if (RematchFailure is not null) return Task.FromException(RematchFailure);
        return Task.CompletedTask;
    }

    public Task<GameDto> StartGameAsync(StartGameCommand command) => throw new NotSupportedException();
    public Task<GameDto> GetGameAsync(Guid gameId) =>
        GetGameHandler is not null ? GetGameHandler(gameId) : Task.FromResult(TestGameFactory.Create(gameId));
    public Task<IReadOnlyList<GameSummaryDto>> ListGamesAsync() =>
        Task.FromResult<IReadOnlyList<GameSummaryDto>>(Array.Empty<GameSummaryDto>());
    public Task DeleteGameAsync(Guid gameId) => Task.CompletedTask;
    public Task<GameDto> RollDiceAsync(Guid gameId, int playerIndex) => throw new NotSupportedException();
    public Task<GameDto> ToggleHoldAsync(Guid gameId, int playerIndex, int dieIndex) => throw new NotSupportedException();
    public Task<GameDto> AnnounceAsync(Guid gameId, int playerIndex, Row row) => throw new NotSupportedException();
    public Task<GameDto> WriteScoreAsync(Guid gameId, int playerIndex, Column column, Row row) => throw new NotSupportedException();
    public Task<IReadOnlyList<AvailableMoveDto>> GetAvailableMovesAsync(Guid gameId, int playerIndex) =>
        Task.FromResult<IReadOnlyList<AvailableMoveDto>>(Array.Empty<AvailableMoveDto>());
    public Task<IReadOnlyList<AvailableMoveDto>> GetAnnouncementCandidatesAsync(Guid gameId, int playerIndex) =>
        Task.FromResult<IReadOnlyList<AvailableMoveDto>>(Array.Empty<AvailableMoveDto>());
    public Task<int> PreviewScoreAsync(Guid gameId, int playerIndex, Row row) => Task.FromResult(0);
    public Task<string> ExportSavedGamesAsync() => Task.FromResult("{}");
    public Task<int> ImportSavedGamesAsync(string json) => Task.FromResult(0);
}

public class GameSessionTests
{
    private static readonly Column[] AllColumns = Enum.GetValues<Column>().Take(7).ToArray();

    [Fact]
    public async Task RefreshAsync_CachesAvailableMovesOnlyForLocalTurnAfterRoll()
    {
        using var sandbox = new SettingsSandbox();
        var gameId = Guid.NewGuid();
        var game = TestGameFactory.Create(gameId, GameMode.TwoPlayer, currentPlayer: 0, roll: 1);
        var service = new ScriptedGameService
        {
            Current = game,
            AvailableMoves = new[] { new AvailableMoveDto(Column.Downward, Row.Ones, 3) }
        };
        var session = new GameSession(service, gameId, localPlayerIndex: 0, isLan: false);

        var loaded = await session.RefreshAsync();

        loaded.Should().Be(game);
        session.LastGame.Should().Be(game);
        session.AvailableMoveCount.Should().Be(1);
        session.ContainsMove(0, Column.Downward, Row.Ones).Should().BeTrue();
        session.TryGetPreview(0, Column.Downward, Row.Ones, out int preview).Should().BeTrue();
        preview.Should().Be(3);

        // Known snapshots skip the extra GetGame call and still refresh moves.
        service.Calls.Clear();
        await session.RefreshAsync(game);
        service.Calls.Should().Equal("moves");

        // Before the first roll there are no move previews.
        var noRoll = TestGameFactory.Create(gameId, GameMode.TwoPlayer, currentPlayer: 0, roll: 0);
        await session.RefreshAsync(noRoll);
        session.AvailableMoveCount.Should().Be(0);
        service.Calls.Should().Equal("moves");
    }

    [Fact]
    public async Task RefreshAsync_OnLanRemoteTurn_DoesNotFetchLocalMoves()
    {
        using var sandbox = new SettingsSandbox();
        var gameId = Guid.NewGuid();
        var game = TestGameFactory.Create(gameId, GameMode.Lan, currentPlayer: 0, roll: 1);
        var service = new ScriptedGameService { Current = game };
        var session = new GameSession(service, gameId, localPlayerIndex: 1, isLan: true);

        await session.RefreshAsync();

        session.IsLocalTurn(game).Should().BeFalse();
        session.IsWaitingForRemote(game).Should().BeTrue();
        session.AvailableMoveCount.Should().Be(0);
        service.Calls.Should().Equal("get");
    }

    [Fact]
    public async Task SessionOperations_ForwardToServiceWithGameIdAndPlayerIndex()
    {
        using var sandbox = new SettingsSandbox();
        var gameId = Guid.NewGuid();
        var service = new ScriptedGameService { Current = TestGameFactory.Create(gameId) };
        var session = new GameSession(service, gameId, localPlayerIndex: 0, isLan: false);

        await session.RollDiceAsync(0);
        await session.ToggleHoldAsync(0, 2);
        await session.AnnounceAsync(0, Row.Yamb);
        await session.WriteScoreAsync(0, Column.Downward, Row.Ones);

        service.Calls.Should().ContainInOrder("roll", "hold:2", "announce:Yamb", "write:Downward:Ones");
    }

    [Fact]
    public async Task TryResyncAsync_RefreshesStateAndSwallowsConnectionFailures()
    {
        using var sandbox = new SettingsSandbox();
        var gameId = Guid.NewGuid();
        var game = TestGameFactory.Create(gameId);
        bool fail = true;
        var service = new ScriptedGameService
        {
            GetGameOverride = _ => fail ? throw new IOException("closed") : game
        };
        var session = new GameSession(service, gameId, 0, isLan: true);

        (await session.TryResyncAsync()).Should().BeFalse();
        session.LastGame.Should().BeNull();

        fail = false;
        (await session.TryResyncAsync()).Should().BeTrue();
        session.LastGame.Should().Be(game);
    }

    [Fact]
    public void TurnHelpers_CoverBotLanAndHotseatModes()
    {
        var bot = TestGameFactory.Create(mode: GameMode.VersusComputer, currentPlayer: 1);
        GameSession.IsBotTurn(bot).Should().BeTrue();
        new GameSession(new ScriptedGameService(), bot.Id, 0, false).IsLocalTurn(bot).Should().BeFalse();
        new GameSession(new ScriptedGameService(), bot.Id, 0, false).IsWaitingForRemote(bot).Should().BeTrue();

        var hotseat = TestGameFactory.Create(mode: GameMode.TwoPlayer, currentPlayer: 1);
        var session = new GameSession(new ScriptedGameService(), hotseat.Id, -1, false);
        session.IsLocalTurn(hotseat).Should().BeTrue();
        session.IsWaitingForRemote(hotseat).Should().BeFalse();
        AllColumns.Should().HaveCount(7);
    }
}

public class BotTurnRunnerTests
{
    private static BotTurnRunner CreateRunner(
        ScriptedGameService service,
        ScriptedBotAdvisor advisor,
        GameRuleset rules,
        List<string> events,
        Action? onNoMove = null)
    {
        return new BotTurnRunner(
            service,
            advisor,
            rules,
            service.Current!.Id,
            dice => { events.Add($"animate:{dice.Dice.Count}"); return Task.CompletedTask; },
            game => { events.Add("refresh"); return Task.CompletedTask; },
            (column, row) => events.Add($"pulse:{column}:{row}"),
            () => events.Add("score"),
            onNoMove ?? (() => events.Add("nomove")),
            delay: (_, _) => Task.CompletedTask);
    }

    [Fact]
    public async Task RunAsync_RollsHoldsAndWritesThenStopsOnHumanTurn()
    {
        using var sandbox = new SettingsSandbox();
        var events = new List<string>();
        var service = new ScriptedGameService
        {
            Current = TestGameFactory.Create(
                mode: GameMode.VersusComputer,
                currentPlayer: 1,
                roll: 0,
                players: 2,
                dice: Enumerable.Repeat(new DieDto(2, false), 6).ToList()),
            AvailableMoves = new[] { new AvailableMoveDto(Column.Downward, Row.Ones, 10) }
        };
        var advisor = new ScriptedBotAdvisor
        {
            AnnouncementSelector = (_, _, _) => null,
            HoldSelector = (_, _) => new[] { 0, 2 },
            FinishSelector = (game, _) => game.RollNumber >= 2,
            MoveSelector = (_, moves) => moves.FirstOrDefault()
        };
        var runner = CreateRunner(service, advisor, GameRuleset.Default, events);

        await runner.RunAsync(CancellationToken.None);

        service.Calls.Should().ContainInOrder("roll", "moves", "hold:0", "hold:2", "roll", "moves", "write:Downward:Ones");
        service.Calls.Count(call => call == "roll").Should().Be(2);
        events.Should().Contain("score");
        events.Should().Contain("pulse:Downward:Ones");
        events.Should().NotContain("nomove");
        runner.IsRunning.Should().BeFalse();
    }

    [Fact]
    public async Task RunAsync_AnnouncesChosenRowAfterFirstRoll()
    {
        using var sandbox = new SettingsSandbox();
        var events = new List<string>();
        var gameId = Guid.NewGuid();
        var service = new ScriptedGameService
        {
            Current = TestGameFactory.Create(gameId, GameMode.VersusComputer, currentPlayer: 1, roll: 0, players: 2),
            AvailableMoves = new[] { new AvailableMoveDto(Column.Announcement, Row.Yamb, 50) },
            AnnouncementCandidates = new[] { new AvailableMoveDto(Column.Announcement, Row.Yamb, 50) }
        };
        var advisor = new ScriptedBotAdvisor
        {
            AnnouncementSelector = (_, _, _) => Row.Yamb,
            FinishSelector = (_, _) => true,
            MoveSelector = (_, _) => null
        };
        var runner = CreateRunner(service, advisor, GameRuleset.Default, events);

        await runner.RunAsync(CancellationToken.None);

        service.Calls.Should().ContainInOrder("roll", "candidates", "announce:Yamb");
        events.Should().Contain("nomove");
    }

    [Fact]
    public async Task RunAsync_ReleasesHeldDiceOnFinalRollWhenHandColumnIsOnlyOption()
    {
        using var sandbox = new SettingsSandbox();
        var events = new List<string>();
        var gameId = Guid.NewGuid();
        var service = new ScriptedGameService
        {
            Current = TestGameFactory.Create(
                gameId,
                GameMode.VersusComputer,
                currentPlayer: 1,
                roll: 3,
                players: 2,
                dice: new[] { new DieDto(5, true), new DieDto(4, false), new DieDto(2, false), new DieDto(2, false), new DieDto(2, false), new DieDto(2, false) }),
            AvailableMoves = Array.Empty<AvailableMoveDto>()
        };
        bool recovered = false;
        int movesCalls = 0;
        var advisor = new ScriptedBotAdvisor { MoveSelector = (_, moves) => moves.FirstOrDefault() };
        var recovering = new RecoveringService(service, () =>
        {
            movesCalls++;
            if (movesCalls == 1) return Array.Empty<AvailableMoveDto>();
            recovered = true;
            return new[] { new AvailableMoveDto(Column.Hand, Row.Yamb, 100) };
        });
        var runner = new BotTurnRunner(
            recovering,
            advisor,
            GameRuleset.Default,
            gameId,
            _ => Task.CompletedTask,
            _ => { events.Add("refresh"); return Task.CompletedTask; },
            (_, _) => events.Add("pulse"),
            () => events.Add("score"),
            () => events.Add("nomove"),
            delay: (_, _) => Task.CompletedTask);

        await runner.RunAsync(CancellationToken.None);

        recovered.Should().BeTrue();
        service.Calls.Should().ContainInOrder("hold:0", "write:Hand:Yamb");
        events.Should().Contain("score");
    }

    [Fact]
    public async Task RunAsync_NoMove_NotifiesOnceAndDoesNotWrite()
    {
        using var sandbox = new SettingsSandbox();
        var events = new List<string>();
        var service = new ScriptedGameService
        {
            Current = TestGameFactory.Create(mode: GameMode.VersusComputer, currentPlayer: 1, roll: 3, players: 2),
            AvailableMoves = Array.Empty<AvailableMoveDto>()
        };
        var advisor = new ScriptedBotAdvisor { MoveSelector = (_, _) => null };
        var runner = CreateRunner(service, advisor, GameRuleset.Default, events);

        await runner.RunAsync(CancellationToken.None);

        events.Should().Contain("nomove");
        service.Calls.Should().NotContain(call => call.StartsWith("write:", StringComparison.Ordinal));
    }

    [Fact]
    public async Task RunAsync_CancelledToken_DoesNoWork()
    {
        using var sandbox = new SettingsSandbox();
        var events = new List<string>();
        var service = new ScriptedGameService
        {
            Current = TestGameFactory.Create(mode: GameMode.VersusComputer, currentPlayer: 1, roll: 0)
        };
        var runner = CreateRunner(service, new ScriptedBotAdvisor(), GameRuleset.Default, events);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await runner.RunAsync(cts.Token);

        service.Calls.Should().BeEmpty();
        runner.IsRunning.Should().BeFalse();
    }

    private sealed class RecoveringService(ScriptedGameService inner, Func<IReadOnlyList<AvailableMoveDto>> moves) : IGameService
    {
        public Task<GameDto> StartGameAsync(StartGameCommand command) => inner.StartGameAsync(command);
        public Task<GameDto> GetGameAsync(Guid gameId) => inner.GetGameAsync(gameId);
        public Task<IReadOnlyList<GameSummaryDto>> ListGamesAsync() => inner.ListGamesAsync();
        public Task DeleteGameAsync(Guid gameId) => inner.DeleteGameAsync(gameId);
        public Task<GameDto> RollDiceAsync(Guid gameId, int playerIndex) => inner.RollDiceAsync(gameId, playerIndex);
        public Task<GameDto> ToggleHoldAsync(Guid gameId, int playerIndex, int dieIndex) => inner.ToggleHoldAsync(gameId, playerIndex, dieIndex);
        public Task<GameDto> AnnounceAsync(Guid gameId, int playerIndex, Row row) => inner.AnnounceAsync(gameId, playerIndex, row);
        public Task<GameDto> WriteScoreAsync(Guid gameId, int playerIndex, Column column, Row row) => inner.WriteScoreAsync(gameId, playerIndex, column, row);
        public Task<IReadOnlyList<AvailableMoveDto>> GetAvailableMovesAsync(Guid gameId, int playerIndex) => Task.FromResult(moves());
        public Task<IReadOnlyList<AvailableMoveDto>> GetAnnouncementCandidatesAsync(Guid gameId, int playerIndex) => inner.GetAnnouncementCandidatesAsync(gameId, playerIndex);
        public Task<int> PreviewScoreAsync(Guid gameId, int playerIndex, Row row) => inner.PreviewScoreAsync(gameId, playerIndex, row);
        public Task<string> ExportSavedGamesAsync() => inner.ExportSavedGamesAsync();
        public Task<int> ImportSavedGamesAsync(string json) => inner.ImportSavedGamesAsync(json);
    }
}

public class LanGameCoordinatorTests
{
    private static LanGameCoordinator CreateCoordinator(
        IGameService service,
        ILanRemoteService? remote,
        LanSession session,
        Guid gameId,
        ManualPollTimer timer,
        Func<GameDto?> lastGame,
        Func<bool>? gameOver = null,
        Func<bool>? busy = null,
        Func<bool>? unloaded = null,
        Func<Task>? refresh = null)
    {
        return new LanGameCoordinator(
            service,
            remote,
            session,
            gameId,
            timer,
            new ImmediateUiDispatcher(),
            lastGame,
            gameOver ?? (() => false),
            busy ?? (() => false),
            unloaded ?? (() => false),
            refresh ?? (() => Task.CompletedTask));
    }

    [Fact]
    public async Task GuestPoll_OnLocalTurn_PingsAndDetectsConnectionLossAfterTwoFailures()
    {
        var gameId = Guid.NewGuid();
        var remote = new FakeRemoteGameService { CurrentGameId = gameId };
        remote.PingFailures.Enqueue(new IOException("drop"));
        remote.PingFailures.Enqueue(new IOException("drop"));
        var session = new LanSession(remote, gameId, 1, null, null);
        var timer = new ManualPollTimer();
        var lastGame = TestGameFactory.Create(gameId, GameMode.Lan, currentPlayer: 1);
        var coordinator = CreateCoordinator(remote, remote, session, gameId, timer, () => lastGame);
        int lost = 0;
        coordinator.ConnectionLost += () => lost++;

        await coordinator.PollAsync();
        lost.Should().Be(0);
        await coordinator.PollAsync();
        lost.Should().Be(1);
        timer.StopCount.Should().Be(1);
        remote.Calls.Should().Equal("ping", "ping");
    }

    [Fact]
    public async Task GuestPoll_WhenGameOverAndHostSwitched_StartsRematch()
    {
        var gameId = Guid.NewGuid();
        var nextId = Guid.NewGuid();
        var remote = new FakeRemoteGameService { CurrentGameId = nextId };
        var session = new LanSession(remote, gameId, 1, null, null);
        var timer = new ManualPollTimer();
        var coordinator = CreateCoordinator(remote, remote, session, gameId, timer, () => TestGameFactory.Create(gameId, GameMode.Lan, isGameOver: true), gameOver: () => true);
        Guid? switched = null;
        coordinator.RematchStarting += id => switched = id;

        await coordinator.PollAsync();

        switched.Should().Be(nextId);
        session.GameId.Should().Be(nextId);
        timer.StopCount.Should().Be(1);
        remote.Calls.Should().Equal("currentId");
    }

    [Fact]
    public async Task HostPoll_RefreshesWhileWaitingForGuest_AndSkipsWhenUnloadedOrBusy()
    {
        var gameId = Guid.NewGuid();
        var service = new ScriptedGameService { Current = TestGameFactory.Create(gameId, GameMode.Lan, currentPlayer: 1) };
        var host = new LanHostServer(service, "Host");
        await using (host)
        {
            var session = new LanSession(service, gameId, 0, host, null);
            var timer = new ManualPollTimer();
            bool busy = false;
            bool unloaded = false;
            int refreshes = 0;
            var coordinator = CreateCoordinator(
                service, null, session, gameId, timer,
                () => TestGameFactory.Create(gameId, GameMode.Lan, currentPlayer: 1),
                busy: () => busy, unloaded: () => unloaded,
                refresh: () => { refreshes++; return Task.CompletedTask; });

            await coordinator.PollAsync();
            refreshes.Should().Be(1);

            busy = true;
            await coordinator.PollAsync();
            refreshes.Should().Be(1);

            busy = false;
            unloaded = true;
            await coordinator.PollAsync();
            refreshes.Should().Be(1);
            coordinator.IsGuestDisconnected.Should().BeTrue();
        }
    }

    [Fact]
    public async Task GuestRematch_SendsRequestAndReportsWaitingOrFailure()
    {
        var gameId = Guid.NewGuid();
        var remote = new FakeRemoteGameService { CurrentGameId = gameId };
        var session = new LanSession(remote, gameId, 1, null, null);
        var coordinator = CreateCoordinator(remote, remote, session, gameId, new ManualPollTimer(), () => null);
        int waiting = 0;
        Exception? failure = null;
        coordinator.RematchWaiting += () => waiting++;
        coordinator.RematchFailed += ex => failure = ex;

        await coordinator.RequestRematchAsync();
        waiting.Should().Be(1);
        failure.Should().BeNull();
        remote.Calls.Should().Contain($"rematch:{gameId}");

        remote.RematchFailure = new IOException("closed");
        await coordinator.RequestRematchAsync();
        failure.Should().BeOfType<IOException>();
    }

    [Fact]
    public async Task HostRematch_CreatesFreshGameOnceAndRaisesSwitch()
    {
        using var sandbox = new SettingsSandbox();
        var oldId = Guid.NewGuid();
        var service = new ScriptedGameService();
        var oldGame = TestGameFactory.Create(oldId, GameMode.Lan, players: 2, columns: 7, dice: Enumerable.Repeat(new DieDto(1, false), 6).ToList());
        service.SetGame(oldGame);
        var freshGame = TestGameFactory.Create(mode: GameMode.Lan, players: 2, columns: 7);
        service.StartGameOverride = _ => Task.FromResult(freshGame);
        var host = new LanHostServer(service, "Host");
        await using (host)
        {
            var session = new LanSession(service, oldId, 0, host, null);
            var timer = new ManualPollTimer();
            var coordinator = CreateCoordinator(service, null, session, oldId, timer, () => oldGame, gameOver: () => true);
            Guid? switched = null;
            Exception? failure = null;
            coordinator.RematchStarting += id => switched = id;
            coordinator.RematchFailed += ex => failure = ex;

            await coordinator.RequestRematchAsync();
            await coordinator.RequestRematchAsync(); // ignored while first rematch is already started

            switched.Should().Be(freshGame.Id);
            failure.Should().BeNull();
            host.CurrentGameId.Should().Be(freshGame.Id);
            session.GameId.Should().Be(freshGame.Id);
            service.Calls.Count(call => call == "start").Should().Be(1);
            timer.StopCount.Should().Be(1);
        }
    }

    [Fact]
    public async Task Deactivate_StopsTimerAndIgnoresFutureTicksAndRequests()
    {
        var gameId = Guid.NewGuid();
        var remote = new FakeRemoteGameService { CurrentGameId = gameId };
        remote.PingFailures.Enqueue(new IOException("drop"));
        var session = new LanSession(remote, gameId, 1, null, null);
        var timer = new ManualPollTimer();
        var coordinator = CreateCoordinator(remote, remote, session, gameId, timer, () => TestGameFactory.Create(gameId, GameMode.Lan, currentPlayer: 1));

        coordinator.Start();
        timer.StartCount.Should().Be(1);
        coordinator.Deactivate();
        timer.StopCount.Should().Be(1);

        await timer.RaiseAsync();
        await coordinator.PollAsync();
        remote.Calls.Should().BeEmpty();
    }
}
