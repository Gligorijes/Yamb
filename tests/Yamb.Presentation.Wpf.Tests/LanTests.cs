using System.Buffers.Binary;
using System.IO;
using FluentAssertions;
using Xunit;
using Yamb.Application.DTOs;
using Yamb.Application.Interfaces;
using Yamb.Domain.Enums;
using Yamb.Presentation.Wpf.Lan;

namespace Yamb.Presentation.Wpf.Tests;

public class LanJsonTests
{
    [Fact]
    public async Task RoundTripsRequest()
    {
        using var stream = new MemoryStream();
        var request = new LanRequest
        {
            Method = LanMethod.WriteScore,
            GameId = Guid.NewGuid(),
            PlayerIndex = 0,
            Column = Column.Maximum,
            Row = Row.Yamb
        };

        await LanJson.WriteAsync(stream, request, CancellationToken.None);
        stream.Position = 0;

        var read = await LanJson.ReadAsync<LanRequest>(stream, CancellationToken.None);

        read.Should().BeEquivalentTo(request);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(LanJson.MaxMessageBytes + 1)]
    public async Task RejectsInvalidFrameLength(int length)
    {
        using var stream = new MemoryStream();
        byte[] prefix = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(prefix, length);
        await stream.WriteAsync(prefix);
        stream.Position = 0;

        var act = () => LanJson.ReadAsync<LanRequest>(stream, CancellationToken.None);

        await act.Should().ThrowAsync<IOException>().WithMessage("*LAN message size*");
    }

    [Fact]
    public async Task RejectsTruncatedFrame()
    {
        using var stream = new MemoryStream();
        byte[] prefix = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(prefix, 100);
        await stream.WriteAsync(prefix);
        await stream.WriteAsync(new byte[] { 1, 2, 3 });
        stream.Position = 0;

        var act = () => LanJson.ReadAsync<LanRequest>(stream, CancellationToken.None);

        await act.Should().ThrowAsync<IOException>();
    }

    [Theory]
    [InlineData("{\"id\":\"x\",\"method\":1,\"gameId\":\"00000000-0000-0000-0000-000000000000\"}")]
    [InlineData("{\"id\":\"x\",\"method\":\"NotAMethod\",\"gameId\":\"00000000-0000-0000-0000-000000000000\"}")]
    public async Task RejectsInvalidEnumValues(string json)
    {
        using var stream = new MemoryStream();
        byte[] payload = System.Text.Encoding.UTF8.GetBytes(json);
        byte[] prefix = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(prefix, payload.Length);
        await stream.WriteAsync(prefix);
        await stream.WriteAsync(payload);
        stream.Position = 0;

        var act = () => LanJson.ReadAsync<LanRequest>(stream, CancellationToken.None);

        await act.Should().ThrowAsync<System.Text.Json.JsonException>();
    }
}

public class LanHostServerTests
{
    [Fact]
    public async Task HostValidatesRequestsAndKeepsGuestIndexAuthoritative()
    {
        var service = new FakeLanGameService();
        await using var server = new LanHostServer(service, "Host");
        server.Start();

        var connectTask = LanClientConnection.ConnectAsync(
            "127.0.0.1",
            server.Port,
            "Guest",
            pin: null,
            CancellationToken.None);

        (await server.GuestHello.WaitAsync(TimeSpan.FromSeconds(5))).Should().Be("Guest");
        server.SetGame(service.GameId);

        var (connection, welcome) = await connectTask.WaitAsync(TimeSpan.FromSeconds(5));
        await using (connection)
        {
            welcome.Ok.Should().BeTrue();
            welcome.GameId.Should().Be(service.GameId);
            welcome.PlayerIndex.Should().Be(1);

            var spoofedRoll = await connection.SendAsync(new LanRequest
            {
                Method = LanMethod.RollDice,
                GameId = service.GameId,
                PlayerIndex = 0
            });

            spoofedRoll.Ok.Should().BeTrue();
            service.RollPlayerIndexes.Should().Equal(1);

            var badDie = await connection.SendAsync(new LanRequest
            {
                Method = LanMethod.ToggleHold,
                GameId = service.GameId,
                DieIndex = 99
            });

            badDie.Ok.Should().BeFalse();
            badDie.ErrorCode.Should().Be(LanErrorCode.InvalidRequest);
            badDie.Error.Should().Contain("Invalid die index");
            service.ToggleCalls.Should().BeEmpty();

            var invalidId = await connection.SendAsync(new LanRequest
            {
                Id = new string('x', 65),
                Method = LanMethod.Ping,
                GameId = service.GameId
            });

            invalidId.Ok.Should().BeFalse();
            invalidId.ErrorCode.Should().Be(LanErrorCode.InvalidRequest);
            invalidId.Error.Should().Contain("Invalid request id");

            var wrongGame = await connection.SendAsync(new LanRequest
            {
                Method = LanMethod.GetGame,
                GameId = Guid.NewGuid()
            });

            wrongGame.Ok.Should().BeFalse();
            wrongGame.ErrorCode.Should().Be(LanErrorCode.InvalidGame);
            wrongGame.Error.Should().Contain("Invalid game");

            var ping = await connection.SendAsync(new LanRequest
            {
                Method = LanMethod.Ping,
                GameId = service.GameId
            });

            ping.Ok.Should().BeTrue();
        }
    }

    [Fact]
    public async Task HostWritesStructuredRequestLogWithCorrelationId()
    {
        string directory = Path.Combine(Path.GetTempPath(), "yamb-lan-log-tests");
        Directory.CreateDirectory(directory);
        string logPath = Path.Combine(directory, $"{Guid.NewGuid():N}.jsonl");
        var service = new FakeLanGameService();
        try
        {
            await using var server = new LanHostServer(service, "Host", logPath: logPath);
            server.Start();
            var connectTask = LanClientConnection.ConnectAsync(
                "127.0.0.1", server.Port, "Guest", pin: null, CancellationToken.None);
            await server.GuestHello.WaitAsync(TimeSpan.FromSeconds(5));
            server.SetGame(service.GameId);
            var (connection, _) = await connectTask.WaitAsync(TimeSpan.FromSeconds(5));
            await using (connection)
            {
                var response = await connection.SendAsync(new LanRequest
                {
                    Id = "req-correlation-42",
                    Method = LanMethod.RollDice,
                    GameId = service.GameId
                });
                response.Ok.Should().BeTrue();
            }

            string? line = null;
            var deadline = DateTime.UtcNow.AddSeconds(5);
            while (DateTime.UtcNow < deadline)
            {
                if (File.Exists(logPath))
                {
                    line = File.ReadLines(logPath)
                        .FirstOrDefault(l => l.Contains("req-correlation-42", StringComparison.Ordinal));
                    if (line is not null) break;
                }
                await Task.Delay(50);
            }

            line.Should().NotBeNull();
            using var document = System.Text.Json.JsonDocument.Parse(line!);
            document.RootElement.GetProperty("Type").GetString().Should().Be("lan_request");
            document.RootElement.GetProperty("RequestId").GetString().Should().Be("req-correlation-42");
            document.RootElement.GetProperty("Method").GetString().Should().Be("RollDice");
            document.RootElement.GetProperty("Ok").GetBoolean().Should().BeTrue();
            document.RootElement.GetProperty("DurationMs").GetInt64().Should().BeGreaterThanOrEqualTo(0);
        }
        finally
        {
            if (File.Exists(logPath)) File.Delete(logPath);
        }
    }

    [Fact]
    public async Task ReconnectTokenAllowsRejoinAndRejectsNewGuest()
    {
        var service = new FakeLanGameService();
        await using var server = new LanHostServer(service, "Host");
        server.Start();

        var connectTask = LanClientConnection.ConnectAsync(
            "127.0.0.1", server.Port, "Guest", pin: null, CancellationToken.None);
        (await server.GuestHello.WaitAsync(TimeSpan.FromSeconds(5))).Should().Be("Guest");
        server.SetGame(service.GameId);
        var (first, welcome) = await connectTask.WaitAsync(TimeSpan.FromSeconds(5));
        welcome.ReconnectToken.Should().NotBeNullOrWhiteSpace();

        try
        {
            var rejectTask = LanClientConnection.ConnectAsync(
                "127.0.0.1", server.Port, "Intruder", pin: null, CancellationToken.None);
            Func<Task> reject = () => rejectTask.WaitAsync(TimeSpan.FromSeconds(5));
            var rejected = await reject.Should().ThrowAsync<LanException>();
            rejected.Which.Code.Should().Be(LanErrorCode.HostBusy);

            await first.DisposeAsync();

            var reconnectTask = LanClientConnection.ConnectAsync(
                "127.0.0.1", server.Port, "Guest", pin: null, CancellationToken.None,
                reconnectToken: welcome.ReconnectToken);
            var (rejoined, welcomeAgain) = await reconnectTask.WaitAsync(TimeSpan.FromSeconds(5));
            await using (rejoined)
            {
                welcomeAgain.Ok.Should().BeTrue();
                welcomeAgain.GameId.Should().Be(service.GameId);
                welcomeAgain.PlayerIndex.Should().Be(1);
                welcomeAgain.ReconnectToken.Should().Be(welcome.ReconnectToken);
                server.IsGuestConnected.Should().BeTrue();

                var roll = await rejoined.SendAsync(new LanRequest
                {
                    Method = LanMethod.RollDice,
                    GameId = service.GameId,
                    PlayerIndex = 0
                });
                roll.Ok.Should().BeTrue();
                service.RollPlayerIndexes.Should().Equal(1);
            }
        }
        finally
        {
            await first.DisposeAsync();
        }
    }

    [Fact]
    public async Task ClientReconnectsAutomaticallyAfterTransportFailure()
    {
        var service = new FakeLanGameService();
        await using var server = new LanHostServer(service, "Host");
        server.Start();

        var connectTask = LanClientConnection.ConnectAsync(
            "127.0.0.1", server.Port, "Guest", pin: null, CancellationToken.None);
        (await server.GuestHello.WaitAsync(TimeSpan.FromSeconds(5))).Should().Be("Guest");
        server.SetGame(service.GameId);
        var (connection, welcome) = await connectTask.WaitAsync(TimeSpan.FromSeconds(5));
        await using (connection)
        {
            welcome.Ok.Should().BeTrue();
            connection.SimulateDisconnectForTests();

            var roll = await connection.SendAsync(new LanRequest
            {
                Method = LanMethod.RollDice,
                GameId = service.GameId,
                PlayerIndex = 0
            }).WaitAsync(TimeSpan.FromSeconds(10));

            roll.Ok.Should().BeTrue();
            connection.IsBroken.Should().BeFalse();
            service.RollPlayerIndexes.Should().Equal(1);
        }
    }
}

internal sealed class FakeLanGameService : IGameService
{
    public Guid GameId { get; } = Guid.NewGuid();
    public List<int> RollPlayerIndexes { get; } = new();
    public List<(int PlayerIndex, int DieIndex)> ToggleCalls { get; } = new();

    private GameDto CurrentGame() => new(
        GameId,
        GameMode.Lan,
        new[] { Column.Downward },
        new[]
        {
            new PlayerDto("Host", EmptySheet()),
            new PlayerDto("Guest", EmptySheet())
        },
        CurrentPlayerIndex: 0,
        new DiceSetDto(new[] { new DieDto(1, false) }),
        RollNumber: 0,
        AnnouncedRow: null,
        AllDiceThrownThisRoll: false,
        IsGameOver: false,
        GameResult.InProgress);

    private static ScoresheetDto EmptySheet() => new(
        new Dictionary<Column, IReadOnlyDictionary<Row, int?>>(),
        new Dictionary<Column, BonusesDto>(),
        new Dictionary<Row, int?>(),
        new BonusesDto(null, null, null),
        new Dictionary<Column, int>(),
        CurrentScore: 0,
        FilledCells: 0,
        TotalCells: 13,
        FinalScore: null);

    public Task<GameDto> StartGameAsync(StartGameCommand command) => throw new NotSupportedException();

    public Task<GameDto> GetGameAsync(Guid gameId) => Task.FromResult(CurrentGame());

    public Task<IReadOnlyList<GameSummaryDto>> ListGamesAsync() =>
        Task.FromResult<IReadOnlyList<GameSummaryDto>>(Array.Empty<GameSummaryDto>());

    public Task DeleteGameAsync(Guid gameId) => Task.CompletedTask;

    public Task<GameDto> RollDiceAsync(Guid gameId, int playerIndex)
    {
        RollPlayerIndexes.Add(playerIndex);
        return Task.FromResult(CurrentGame());
    }

    public Task<GameDto> ToggleHoldAsync(Guid gameId, int playerIndex, int dieIndex)
    {
        ToggleCalls.Add((playerIndex, dieIndex));
        return Task.FromResult(CurrentGame());
    }

    public Task<GameDto> AnnounceAsync(Guid gameId, int playerIndex, Row row) =>
        Task.FromResult(CurrentGame());

    public Task<GameDto> WriteScoreAsync(Guid gameId, int playerIndex, Column column, Row row) =>
        Task.FromResult(CurrentGame());

    public Task<IReadOnlyList<AvailableMoveDto>> GetAvailableMovesAsync(Guid gameId, int playerIndex) =>
        Task.FromResult<IReadOnlyList<AvailableMoveDto>>(Array.Empty<AvailableMoveDto>());

    public Task<IReadOnlyList<AvailableMoveDto>> GetAnnouncementCandidatesAsync(Guid gameId, int playerIndex) =>
        Task.FromResult<IReadOnlyList<AvailableMoveDto>>(Array.Empty<AvailableMoveDto>());

    public Task<int> PreviewScoreAsync(Guid gameId, int playerIndex, Row row) =>
        Task.FromResult(0);

    public Task<string> ExportSavedGamesAsync() =>
        Task.FromResult("{}");

    public Task<int> ImportSavedGamesAsync(string json) =>
        Task.FromResult(0);
}
