using Yamb.Application.Interfaces;

namespace Yamb.Presentation.Wpf.Lan;

public sealed class LanSession : IAsyncDisposable
{
    public LanSession(IGameService service, Guid gameId, int localPlayerIndex, LanHostServer? hostServer, LanClientConnection? connection)
    {
        Service = service;
        GameId = gameId;
        LocalPlayerIndex = localPlayerIndex;
        HostServer = hostServer;
        Connection = connection;
    }

    public IGameService Service { get; }
    public Guid GameId { get; set; }
    public int LocalPlayerIndex { get; }
    public LanHostServer? HostServer { get; }
    public LanClientConnection? Connection { get; }
    public bool IsHost => HostServer is not null;

    public async ValueTask DisposeAsync()
    {
        if (Connection is not null)
            await Connection.DisposeAsync();
        if (HostServer is not null)
            await HostServer.DisposeAsync();
    }
}
