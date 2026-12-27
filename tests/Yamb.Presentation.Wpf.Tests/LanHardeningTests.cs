using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using FluentAssertions;
using Xunit;
using Yamb.Application.DTOs;
using Yamb.Application.Exceptions;
using Yamb.Application.Interfaces;
using Yamb.Application.Models;
using Yamb.Application.Services;
using Yamb.Domain.Aggregates;
using Yamb.Domain.Enums;
using Yamb.Domain.Rules;
using Yamb.Presentation.Wpf.Lan;

namespace Yamb.Presentation.Wpf.Tests;

public class LanProtocolTests
{
    [Fact]
    public void ProtocolVersionIs4_AndSingleFrameLimitIs256KiB()
    {
        LanProtocol.Version.Should().Be(4);
        LanProtocol.MaxMessageBytes.Should().Be(256 * 1024);
        LanJson.MaxMessageBytes.Should().Be(LanProtocol.MaxMessageBytes);
    }

    [Fact]
    public void CertificateAuthTag_DependsOnPinAndCertificate()
    {
        byte[] certificate = Encoding.UTF8.GetBytes("ephemeral-lan-certificate");
        string tag = LanCertificateAuth.ComputeTag(certificate, "4321");

        tag.Should().NotBeNullOrWhiteSpace();
        LanCertificateAuth.Verify(certificate, "4321", tag).Should().BeTrue();
        LanCertificateAuth.Verify(certificate, "0000", tag).Should().BeFalse();
        LanCertificateAuth.ComputeTag(certificate, "0000").Should().NotBe(tag);
        LanCertificateAuth.ComputeTag(Encoding.UTF8.GetBytes("other-cert"), "4321").Should().NotBe(tag);
    }

    [Fact]
    public void VerificationCode_IsStableFourHexPairsFromCertificateHash()
    {
        byte[] certificate = { 1, 2, 3, 4, 5 };
        string code = LanCertificateAuth.CertificateCode(certificate);

        code.Should().MatchRegex("^[0-9A-F]{4}-[0-9A-F]{4}$");
        byte[] hash = SHA256.HashData(certificate);
        code.Should().Be($"{hash[0]:X2}{hash[1]:X2}-{hash[2]:X2}{hash[3]:X2}");
    }
}

public class LanIntegrationTests
{
    private sealed class InMemoryGameRepository : IGameRepository
    {
        private readonly Dictionary<Guid, YambGame> _games = new();

        public Task<YambGame?> GetByIdAsync(Guid id) =>
            Task.FromResult(_games.TryGetValue(id, out var game) ? game : null);

        public Task SaveAsync(YambGame game)
        {
            _games[game.Id] = game;
            return Task.CompletedTask;
        }

        public Task DeleteAsync(Guid id)
        {
            _games.Remove(id);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<GameSummaryDto>> ListSummariesAsync() =>
            Task.FromResult<IReadOnlyList<GameSummaryDto>>(
                _games.Values.Select(g => GameSummaryDto.FromGame(g, DateTime.UtcNow)).ToList());

        public Task<IReadOnlyList<YambGame>> ListAllAsync() =>
            Task.FromResult<IReadOnlyList<YambGame>>(_games.Values.ToList());
    }

    private sealed class NullLeaderboardService : ILeaderboardService
    {
        public Task<IReadOnlyList<LeaderboardEntryDto>> GetTopScoresAsync(int columnCount, int? count = null) =>
            Task.FromResult<IReadOnlyList<LeaderboardEntryDto>>(Array.Empty<LeaderboardEntryDto>());

        public Task<IReadOnlyList<LeaderboardEntryDto>> GetTopScoresAsync(LeaderboardFilter filter, int? count = null) =>
            Task.FromResult<IReadOnlyList<LeaderboardEntryDto>>(Array.Empty<LeaderboardEntryDto>());

        public Task<bool> IsHighScoreAsync(int columnCount, int score) => Task.FromResult(false);
        public Task<bool> SubmitScoreAsync(int columnCount, string participants, int score) => Task.FromResult(false);
        public Task<bool> SubmitScoreAsync(int columnCount, Guid gameId, string participants, int score) => Task.FromResult(false);
        public Task<bool> SubmitScoreAsync(Guid gameId, string participants, int score, int columnCount, int diceCount, GameMode mode) => Task.FromResult(false);
        public Task ClearScoresAsync(int columnCount) => Task.CompletedTask;
    }

    private sealed class NoOpAnalyticsService : IAnalyticsService
    {
        public Task TrackGameStartedAsync(GameMode mode) => Task.CompletedTask;
        public Task TrackGameCompletedAsync(GameMode mode, IReadOnlyList<PlayerScoreDto> finalScores) => Task.CompletedTask;
        public Task TrackHighScoreAchievedAsync(int score, string playerName) => Task.CompletedTask;
        public Task TrackColumnUsageAsync(Column column, Row row, int score) => Task.CompletedTask;
    }

    private static IGameService CreateService() =>
        new GameService(
            new InMemoryGameRepository(),
            new NullLeaderboardService(),
            new NoOpAnalyticsService(),
            GameRuleset.Default);

    [Fact]
    public async Task HostAndGuest_PlayMovesOverLoopback()
    {
        var service = CreateService();
        await using var server = new LanHostServer(service, "Host", "1234");
        server.Start();

        var connectTask = LanClientConnection.ConnectAsync("127.0.0.1", server.Port, "Guest", "1234", CancellationToken.None);
        string guestName = await server.GuestHello.WaitAsync(TimeSpan.FromSeconds(10));
        guestName.Should().Be("Guest");

        var game = await service.StartGameAsync(new StartGameCommand(GameMode.Lan, new[] { "Host", "Guest" }));
        server.SetGame(game.Id);

        var (connection, welcome) = await connectTask.WaitAsync(TimeSpan.FromSeconds(10));
        await using (connection)
        {
            welcome.Ok.Should().BeTrue();
            welcome.GameId.Should().Be(game.Id);
            welcome.PlayerIndex.Should().Be(1);
            welcome.ErrorCode.Should().Be(LanErrorCode.None);
            welcome.HostFingerprint.Should().Be(server.CertificateCode);
            welcome.HostFingerprint.Should().MatchRegex("^[0-9A-F]{4}-[0-9A-F]{4}$");

            var remote = new RemoteGameService(connection);
            var snapshot = await remote.GetGameAsync(game.Id);
            snapshot.Id.Should().Be(game.Id);

            // Host plays the first turn.
            await service.RollDiceAsync(game.Id, 0);
            await service.WriteScoreAsync(game.Id, 0, Column.Downward, Row.Ones);

            // Guest now rolls and writes through the encrypted LAN bridge.
            var rolled = await remote.RollDiceAsync(game.Id, 1);
            rolled.CurrentPlayerIndex.Should().Be(1);
            rolled.RollNumber.Should().Be(1);

            var moves = await remote.GetAvailableMovesAsync(game.Id, 1);
            moves.Should().NotBeEmpty();
            int expectedPreview = await service.PreviewScoreAsync(game.Id, 1, Row.Ones);
            (await remote.PreviewScoreAsync(game.Id, 1, Row.Ones)).Should().Be(expectedPreview);

            var written = await remote.WriteScoreAsync(game.Id, 1, Column.Downward, Row.Ones);
            written.CurrentPlayerIndex.Should().Be(0);
            written.Players[1].Scoresheet.FilledCells.Should().Be(1);
        }
    }

    [Fact]
    public async Task WrongPin_IsRejected_ThenCorrectPinCanJoin()
    {
        var service = CreateService();
        await using var server = new LanHostServer(service, "Host", "4321");
        server.Start();

        var rejected = () => LanClientConnection.ConnectAsync(
            "127.0.0.1", server.Port, "Intruder", "0000", CancellationToken.None);
        var rejectedEx = await rejected.Should().ThrowAsync<LanException>();
        rejectedEx.Which.Code.Should().Be(LanErrorCode.BadPin);

        var connectTask = LanClientConnection.ConnectAsync(
            "127.0.0.1", server.Port, "Guest", "4321", CancellationToken.None);
        string guestName = await server.GuestHello.WaitAsync(TimeSpan.FromSeconds(10));
        guestName.Should().Be("Guest");

        var game = await service.StartGameAsync(new StartGameCommand(GameMode.Lan, new[] { "Host", "Guest" }));
        server.SetGame(game.Id);
        var (connection, welcome) = await connectTask.WaitAsync(TimeSpan.FromSeconds(10));
        await using (connection)
        {
            welcome.Ok.Should().BeTrue();
            welcome.PlayerIndex.Should().Be(1);
            welcome.CertificateAuthTag.Should().NotBeNullOrWhiteSpace();
        }
    }

    [Fact]
    public async Task Remote_WriteOnWrongTurn_ReturnsErrorFromHost()
    {
        var service = CreateService();
        await using var server = new LanHostServer(service, "Host");
        server.Start();

        var connectTask = LanClientConnection.ConnectAsync("127.0.0.1", server.Port, "Guest", null, CancellationToken.None);
        await server.GuestHello.WaitAsync(TimeSpan.FromSeconds(10));
        var game = await service.StartGameAsync(new StartGameCommand(GameMode.Lan, new[] { "Host", "Guest" }));
        server.SetGame(game.Id);

        var (connection, _) = await connectTask.WaitAsync(TimeSpan.FromSeconds(10));
        await using (connection)
        {
            var remote = new RemoteGameService(connection);
            var act = () => remote.RollDiceAsync(game.Id, 1);
            (await act.Should().ThrowAsync<GameException>())
                .Which.Code.Should().Be(GameErrorCode.InvalidState);
        }
    }

    [Fact]
    public async Task Discovery_FindsRunningHost()
    {
        await using var announcer = new LanDiscoveryAnnouncer("Test Host", 5555);
        announcer.Start();
        await Task.Delay(150);

        var hosts = await LanDiscoveryClient.DiscoverAsync(TimeSpan.FromMilliseconds(700));

        hosts.Should().Contain(host => host.Name == "Test Host" && host.Port == 5555);
    }

    [Fact]
    public async Task Guest_ResumeTokenReconnectsToSameGame()
    {
        var service = CreateService();
        await using var server = new LanHostServer(service, "Host");
        server.Start();

        var firstConnect = LanClientConnection.ConnectAsync(
            "127.0.0.1", server.Port, "Guest", null, CancellationToken.None);
        await server.GuestHello.WaitAsync(TimeSpan.FromSeconds(10));
        var game = await service.StartGameAsync(new StartGameCommand(GameMode.Lan, new[] { "Host", "Guest" }));
        server.SetGame(game.Id);

        var (firstConnection, firstWelcome) = await firstConnect.WaitAsync(TimeSpan.FromSeconds(10));
        firstWelcome.Ok.Should().BeTrue();
        firstWelcome.ReconnectToken.Should().NotBeNullOrWhiteSpace();
        await firstConnection.DisposeAsync();

        var (secondConnection, secondWelcome) = await LanClientConnection.ConnectAsync(
            "127.0.0.1", server.Port, "Guest", null, CancellationToken.None, firstWelcome.ReconnectToken);
        await using (secondConnection)
        {
            secondWelcome.Ok.Should().BeTrue();
            secondWelcome.GameId.Should().Be(game.Id);
            secondWelcome.PlayerIndex.Should().Be(1);

            var remote = new RemoteGameService(secondConnection);
            var state = await remote.GetCurrentGameAsync();
            state.Id.Should().Be(game.Id);
        }
    }

    [Fact]
    public async Task Guest_RequestRematch_NotifiesHostAndSwitchesGame()
    {
        var service = CreateService();
        await using var server = new LanHostServer(service, "Host");
        server.Start();

        var connectTask = LanClientConnection.ConnectAsync(
            "127.0.0.1", server.Port, "Guest", null, CancellationToken.None);
        await server.GuestHello.WaitAsync(TimeSpan.FromSeconds(10));
        var firstGame = await service.StartGameAsync(new StartGameCommand(GameMode.Lan, new[] { "Host", "Guest" }));
        server.SetGame(firstGame.Id);

        var (connection, welcome) = await connectTask.WaitAsync(TimeSpan.FromSeconds(10));
        await using (connection)
        {
            welcome.Ok.Should().BeTrue();
            var rematchRequested = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            server.RematchRequested += () => rematchRequested.TrySetResult(true);

            var remote = new RemoteGameService(connection);
            await remote.RequestRematchAsync(firstGame.Id);
            (await rematchRequested.Task.WaitAsync(TimeSpan.FromSeconds(5))).Should().BeTrue();

            var secondGame = await service.StartGameAsync(new StartGameCommand(GameMode.Lan, new[] { "Host", "Guest" }));
            server.SetGame(secondGame.Id);

            var current = await remote.GetCurrentGameAsync();
            current.Id.Should().Be(secondGame.Id);
            server.CurrentGameId.Should().Be(secondGame.Id);
        }
    }

    [Fact]
    public async Task Guest_GetCurrentSessionIdWorksWhileFinishedGameIsGone()
    {
        var service = CreateService();
        await using var server = new LanHostServer(service, "Host");
        server.Start();

        var connectTask = LanClientConnection.ConnectAsync(
            "127.0.0.1", server.Port, "Guest", null, CancellationToken.None);
        await server.GuestHello.WaitAsync(TimeSpan.FromSeconds(10));
        var game = await service.StartGameAsync(new StartGameCommand(GameMode.Lan, new[] { "Host", "Guest" }));
        server.SetGame(game.Id);
        var (connection, welcome) = await connectTask.WaitAsync(TimeSpan.FromSeconds(10));
        await using (connection)
        {
            welcome.Ok.Should().BeTrue();
            await service.DeleteGameAsync(game.Id);

            var remote = new RemoteGameService(connection);
            (await remote.GetCurrentGameIdAsync()).Should().Be(game.Id);
        }
    }

    [Fact]
    public async Task Guest_AutoReconnectsAfterConnectionDrop_AndRetriesReadOnlyRequest()
    {
        var service = CreateService();
        await using var server = new LanHostServer(service, "Host");
        server.Start();

        var connectTask = LanClientConnection.ConnectAsync(
            "127.0.0.1", server.Port, "Guest", null, CancellationToken.None);
        await server.GuestHello.WaitAsync(TimeSpan.FromSeconds(10));
        var game = await service.StartGameAsync(new StartGameCommand(GameMode.Lan, new[] { "Host", "Guest" }));
        server.SetGame(game.Id);

        var (connection, welcome) = await connectTask.WaitAsync(TimeSpan.FromSeconds(10));
        await using (connection)
        {
            welcome.Ok.Should().BeTrue();
            var remote = new RemoteGameService(connection);
            (await remote.GetGameAsync(game.Id)).Id.Should().Be(game.Id);

            server.SimulateGuestDisconnectForTests();
            await Task.Delay(150);

            var reconnected = await remote.GetCurrentGameAsync();
            reconnected.Id.Should().Be(game.Id);
            (await remote.GetGameAsync(game.Id)).Id.Should().Be(game.Id);
            connection.IsBroken.Should().BeFalse();
        }
    }

    [Fact]
    public async Task Guest_MutatingRequestIsNotRetriedAfterReconnect()
    {
        var service = CreateService();
        await using var server = new LanHostServer(service, "Host");
        server.Start();

        var connectTask = LanClientConnection.ConnectAsync(
            "127.0.0.1", server.Port, "Guest", null, CancellationToken.None);
        await server.GuestHello.WaitAsync(TimeSpan.FromSeconds(10));
        var game = await service.StartGameAsync(new StartGameCommand(GameMode.Lan, new[] { "Host", "Guest" }));
        server.SetGame(game.Id);

        var (connection, welcome) = await connectTask.WaitAsync(TimeSpan.FromSeconds(10));
        await using (connection)
        {
            welcome.Ok.Should().BeTrue();
            var remote = new RemoteGameService(connection);

            server.SimulateGuestDisconnectForTests();
            await Task.Delay(150);

            var act = () => remote.RollDiceAsync(game.Id, 1);
            var outcomeUnknown = await act.Should().ThrowAsync<LanRequestOutcomeUnknownException>();
            outcomeUnknown.Which.Code.Should().Be(LanErrorCode.MoveOutcomeUnknown);
            outcomeUnknown.Which.Method.Should().Be(LanMethod.RollDice);

            // The reconnected connection still works and the dropped roll was not
            // replayed against the host.
            var state = await remote.GetGameAsync(game.Id);
            state.RollNumber.Should().Be(0);
        }
    }

    [Fact]
    public async Task Guest_RequestRematch_WithStaleGameId_IsRejectedWithoutNotifyingHost()
    {
        var service = CreateService();
        await using var server = new LanHostServer(service, "Host");
        server.Start();

        var connectTask = LanClientConnection.ConnectAsync(
            "127.0.0.1", server.Port, "Guest", null, CancellationToken.None);
        await server.GuestHello.WaitAsync(TimeSpan.FromSeconds(10));
        var game = await service.StartGameAsync(new StartGameCommand(GameMode.Lan, new[] { "Host", "Guest" }));
        server.SetGame(game.Id);

        var (connection, welcome) = await connectTask.WaitAsync(TimeSpan.FromSeconds(10));
        await using (connection)
        {
            welcome.Ok.Should().BeTrue();
            bool notified = false;
            server.RematchRequested += () => notified = true;
            var remote = new RemoteGameService(connection);

            Func<Task> stale = () => remote.RequestRematchAsync(Guid.NewGuid());
            var ex = await stale.Should().ThrowAsync<LanException>();
            ex.Which.Code.Should().Be(LanErrorCode.InvalidGame);
            notified.Should().BeFalse();
        }
    }

    [Fact]
    public async Task Guest_JoinRejectedByHost_ReportsHostRejected()
    {
        var service = CreateService();
        await using var server = new LanHostServer(
            service,
            "Host",
            approveJoin: _ => Task.FromResult(false));
        server.Start();

        var act = () => LanClientConnection.ConnectAsync(
            "127.0.0.1", server.Port, "Guest", null, CancellationToken.None);

        var ex = await act.Should().ThrowAsync<LanException>();
        ex.Which.Code.Should().Be(LanErrorCode.HostRejected);
    }

    [Fact]
    public async Task Guest_JoinApprovalTimeout_ReportsHostRejected()
    {
        var service = CreateService();
        var never = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var server = new LanHostServer(
            service,
            "Host",
            approveJoin: _ => never.Task,
            joinApprovalTimeout: TimeSpan.FromMilliseconds(200));
        server.Start();

        var act = () => LanClientConnection.ConnectAsync(
            "127.0.0.1", server.Port, "Guest", null, CancellationToken.None);

        var ex = await act.Should().ThrowAsync<LanException>();
        ex.Which.Code.Should().Be(LanErrorCode.HostRejected);
    }

    [Fact]
    public async Task Guest_InvalidName_IsRejectedWithoutBlockingHost()
    {
        var service = CreateService();
        await using var server = new LanHostServer(service, "Host");
        server.Start();

        string tooLong = new('x', Player.MaxNameLength + 1);
        Func<Task> connectLong = () => LanClientConnection.ConnectAsync(
            "127.0.0.1", server.Port, tooLong, null, CancellationToken.None);
        var longEx = await connectLong.Should().ThrowAsync<LanException>();
        longEx.Which.Code.Should().Be(LanErrorCode.InvalidName);

        Func<Task> connectControl = () => LanClientConnection.ConnectAsync(
            "127.0.0.1", server.Port, "Bad\nName", null, CancellationToken.None);
        var controlEx = await connectControl.Should().ThrowAsync<LanException>();
        controlEx.Which.Code.Should().Be(LanErrorCode.InvalidName);

        Func<Task> connectBlank = () => LanClientConnection.ConnectAsync(
            "127.0.0.1", server.Port, "   ", null, CancellationToken.None);
        var blankEx = await connectBlank.Should().ThrowAsync<LanException>();
        blankEx.Which.Code.Should().Be(LanErrorCode.InvalidName);

        var connectTask = LanClientConnection.ConnectAsync(
            "127.0.0.1", server.Port, "Guest", null, CancellationToken.None);
        await server.GuestHello.WaitAsync(TimeSpan.FromSeconds(10));
        var game = await service.StartGameAsync(new StartGameCommand(GameMode.Lan, new[] { "Host", "Guest" }));
        server.SetGame(game.Id);
        var (connection, welcome) = await connectTask.WaitAsync(TimeSpan.FromSeconds(10));
        await using (connection)
        {
            welcome.Ok.Should().BeTrue();
        }
    }

    [Fact]
    public async Task Guest_DuplicateHostName_IsRejected()
    {
        var service = CreateService();
        await using var server = new LanHostServer(service, "Host");
        server.Start();

        Func<Task> connect = () => LanClientConnection.ConnectAsync(
            "127.0.0.1", server.Port, "host", null, CancellationToken.None);
        var ex = await connect.Should().ThrowAsync<LanException>();

        ex.Which.Code.Should().Be(LanErrorCode.NameTaken);
    }

    [Fact]
    public async Task TooManyWrongPins_LockOutEvenCorrectPin()
    {
        var service = CreateService();
        await using var server = new LanHostServer(service, "Host", "4321");
        server.Start();

        for (int i = 0; i < LanHostServer.MaxPinAttempts; i++)
        {
            Func<Task> wrongPin = () => LanClientConnection.ConnectAsync(
                "127.0.0.1", server.Port, "Intruder", "0000", CancellationToken.None);
            var wrong = await wrongPin.Should().ThrowAsync<LanException>();
            wrong.Which.Code.Should().Be(LanErrorCode.BadPin);
        }

        Func<Task> lockedPin = () => LanClientConnection.ConnectAsync(
            "127.0.0.1", server.Port, "Guest", "4321", CancellationToken.None);
        var locked = await lockedPin.Should().ThrowAsync<LanException>();
        locked.Which.Code.Should().Be(LanErrorCode.TooManyAttempts);
    }

    [Fact]
    public async Task ReconnectWithValidToken_IsNotBlockedByPinLockout()
    {
        var service = CreateService();
        await using var server = new LanHostServer(service, "Host", "4321");
        server.Start();

        var connectTask = LanClientConnection.ConnectAsync(
            "127.0.0.1", server.Port, "Guest", "4321", CancellationToken.None);
        await server.GuestHello.WaitAsync(TimeSpan.FromSeconds(10));
        var game = await service.StartGameAsync(new StartGameCommand(GameMode.Lan, new[] { "Host", "Guest" }));
        server.SetGame(game.Id);
        var (first, welcome) = await connectTask.WaitAsync(TimeSpan.FromSeconds(10));
        await first.DisposeAsync();
        server.SimulateGuestDisconnectForTests();

        var recordFailure = typeof(LanHostServer).GetMethod(
            "RecordPinFailure", BindingFlags.Instance | BindingFlags.NonPublic);
        recordFailure.Should().NotBeNull();
        for (int i = 0; i < LanHostServer.MaxPinAttempts; i++)
            recordFailure!.Invoke(server, new object[] { IPAddress.Loopback });

        var isLocked = typeof(LanHostServer).GetMethod(
            "IsPinLocked", BindingFlags.Instance | BindingFlags.NonPublic);
        isLocked!.Invoke(server, new object[] { IPAddress.Loopback }).Should().Be(true);

        var (reconnected, welcomeAgain) = await LanClientConnection.ConnectAsync(
            "127.0.0.1", server.Port, "Guest", "4321", CancellationToken.None, welcome.ReconnectToken)
            .WaitAsync(TimeSpan.FromSeconds(10));
        await using (reconnected)
        {
            welcomeAgain.Ok.Should().BeTrue();
            welcomeAgain.GameId.Should().Be(game.Id);
        }
    }

    [Fact]
    public async Task SilentProbe_DoesNotBlockRealGuestHandshake()
    {
        var service = CreateService();
        await using var server = new LanHostServer(service, "Host");
        server.Start();

        using var silentProbe = new TcpClient();
        await silentProbe.ConnectAsync("127.0.0.1", server.Port);

        var connectTask = LanClientConnection.ConnectAsync(
            "127.0.0.1", server.Port, "Guest", null, CancellationToken.None);
        string guestName = await server.GuestHello.WaitAsync(TimeSpan.FromSeconds(3));
        guestName.Should().Be("Guest");

        var game = await service.StartGameAsync(new StartGameCommand(GameMode.Lan, new[] { "Host", "Guest" }));
        server.SetGame(game.Id);
        var (connection, welcome) = await connectTask.WaitAsync(TimeSpan.FromSeconds(10));
        await using (connection)
        {
            welcome.Ok.Should().BeTrue();
        }
    }

    [Fact]
    public async Task MalformedAndOversizedFrames_AreIgnoredAndHostKeepsListening()
    {
        var service = CreateService();
        await using var server = new LanHostServer(service, "Host");
        server.Start();

        using (var oversized = new TcpClient())
        {
            await oversized.ConnectAsync("127.0.0.1", server.Port);
            var stream = oversized.GetStream();
            await stream.WriteAsync(BitConverter.GetBytes(LanProtocol.MaxMessageBytes + 1));
            await stream.FlushAsync();
        }

        using (var malformed = new TcpClient())
        {
            await malformed.ConnectAsync("127.0.0.1", server.Port);
            var stream = malformed.GetStream();
            byte[] payload = Encoding.UTF8.GetBytes("not-json");
            await stream.WriteAsync(BitConverter.GetBytes(payload.Length));
            await stream.WriteAsync(payload);
            await stream.FlushAsync();
        }

        await Task.Delay(100);

        var connectTask = LanClientConnection.ConnectAsync(
            "127.0.0.1", server.Port, "Guest", null, CancellationToken.None);
        await server.GuestHello.WaitAsync(TimeSpan.FromSeconds(10));
        var game = await service.StartGameAsync(new StartGameCommand(GameMode.Lan, new[] { "Host", "Guest" }));
        server.SetGame(game.Id);
        var (connection, welcome) = await connectTask.WaitAsync(TimeSpan.FromSeconds(10));
        await using (connection)
        {
            welcome.Ok.Should().BeTrue();
        }
    }

    [Fact]
    public async Task ConnectAsync_ServerClosesWithoutWelcome_WrapsTransportErrorInLanException()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var serve = Task.Run(async () =>
        {
            using var accepted = await listener.AcceptTcpClientAsync();
            await Task.Delay(50);
            accepted.Close();
        });
        try
        {
            Func<Task> connect = () => LanClientConnection.ConnectAsync(
                "127.0.0.1", port, "Guest", null, CancellationToken.None);
            var ex = await connect.Should().ThrowAsync<LanException>();
            ex.Which.Code.Should().BeOneOf(LanErrorCode.ConnectionClosed, LanErrorCode.InvalidMessage);
        }
        finally
        {
            listener.Stop();
            await serve.WaitAsync(TimeSpan.FromSeconds(5));
        }
    }

    [Fact]
    public async Task HandshakeLimit_RejectsExtraClientWithHostBusy()
    {
        var service = CreateService();
        await using var server = new LanHostServer(service, "Host");
        server.Start();

        var probes = new List<TcpClient>();
        try
        {
            for (int i = 0; i < LanHostServer.MaxPendingHandshakes; i++)
            {
                var probe = new TcpClient();
                await probe.ConnectAsync("127.0.0.1", server.Port);
                probes.Add(probe);
            }
            await Task.Delay(200);

            Func<Task> connect = () => LanClientConnection.ConnectAsync(
                "127.0.0.1", server.Port, "Guest", null, CancellationToken.None);
            var ex = await connect.Should().ThrowAsync<LanException>();
            ex.Which.Code.Should().Be(LanErrorCode.HostBusy);
        }
        finally
        {
            foreach (var probe in probes) probe.Dispose();
        }
    }

    [Fact]
    public async Task Remote_ServerError_DoesNotLeakExceptionDetails()
    {
        var inner = CreateService();
        var faulty = new FaultInjectingGameService(inner);
        await using var server = new LanHostServer(faulty, "Host");
        server.Start();

        var connectTask = LanClientConnection.ConnectAsync(
            "127.0.0.1", server.Port, "Guest", null, CancellationToken.None);
        await server.GuestHello.WaitAsync(TimeSpan.FromSeconds(10));
        var game = await inner.StartGameAsync(new StartGameCommand(GameMode.Lan, new[] { "Host", "Guest" }));
        server.SetGame(game.Id);

        var (connection, welcome) = await connectTask.WaitAsync(TimeSpan.FromSeconds(10));
        await using (connection)
        {
            welcome.Ok.Should().BeTrue();
            var remote = new RemoteGameService(connection);
            Func<Task<GameDto>> load = () => remote.GetGameAsync(game.Id);
            var ex = await load.Should().ThrowAsync<LanException>();
            ex.Which.Code.Should().Be(LanErrorCode.ServerError);
            ex.Which.Message.Should().NotContain("secret");
            ex.Which.Message.Should().NotContain("InvalidCast");
        }
    }

    private sealed class FaultInjectingGameService(IGameService inner) : IGameService
    {
        public Task<GameDto> StartGameAsync(StartGameCommand command) => inner.StartGameAsync(command);
        public Task<GameDto> GetGameAsync(Guid gameId) => throw new InvalidCastException("secret internal detail");
        public Task<IReadOnlyList<GameSummaryDto>> ListGamesAsync() => inner.ListGamesAsync();
        public Task DeleteGameAsync(Guid gameId) => inner.DeleteGameAsync(gameId);
        public Task<GameDto> RollDiceAsync(Guid gameId, int playerIndex) => inner.RollDiceAsync(gameId, playerIndex);
        public Task<GameDto> ToggleHoldAsync(Guid gameId, int playerIndex, int dieIndex) => inner.ToggleHoldAsync(gameId, playerIndex, dieIndex);
        public Task<GameDto> AnnounceAsync(Guid gameId, int playerIndex, Row row) => inner.AnnounceAsync(gameId, playerIndex, row);
        public Task<GameDto> WriteScoreAsync(Guid gameId, int playerIndex, Column column, Row row) => inner.WriteScoreAsync(gameId, playerIndex, column, row);
        public Task<IReadOnlyList<AvailableMoveDto>> GetAvailableMovesAsync(Guid gameId, int playerIndex) => inner.GetAvailableMovesAsync(gameId, playerIndex);
        public Task<IReadOnlyList<AvailableMoveDto>> GetAnnouncementCandidatesAsync(Guid gameId, int playerIndex) => inner.GetAnnouncementCandidatesAsync(gameId, playerIndex);
        public Task<int> PreviewScoreAsync(Guid gameId, int playerIndex, Row row) => inner.PreviewScoreAsync(gameId, playerIndex, row);
        public Task<string> ExportSavedGamesAsync() => inner.ExportSavedGamesAsync();
        public Task<int> ImportSavedGamesAsync(string json) => inner.ImportSavedGamesAsync(json);
    }
}
