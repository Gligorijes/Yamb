namespace Yamb.Presentation.Wpf.Lan;

internal static class LanProtocol
{
    public const string Kind = "yamb-lan";
    public const int Version = 4;

    /// <summary>
    /// Single framing limit for every LAN message. 256 KiB leaves ample room for
    /// the largest game DTO (4 players / 10 columns) while bounding memory per frame.
    /// </summary>
    public const int MaxMessageBytes = 256 * 1024;

    public const int MaxRequestIdLength = 64;
    public const int MaxRequestsPerSecond = 40;
    public const int RateLimitWindowMs = 1000;

    public const int SocketTimeoutMs = 15000;
    public const int ClientSocketTimeoutMs = 10000;

    public static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(5);
    public static readonly TimeSpan HelloTimeout = TimeSpan.FromSeconds(10);
    public static readonly TimeSpan ApprovalTimeout = TimeSpan.FromSeconds(60);
    public static readonly TimeSpan RejectTimeout = TimeSpan.FromSeconds(5);
    public static readonly TimeSpan WelcomeTimeout = TimeSpan.FromSeconds(10);
    public static readonly TimeSpan WelcomeReadTimeout = TimeSpan.FromSeconds(60);
    public static readonly TimeSpan ReadTimeout = TimeSpan.FromSeconds(20);
    public static readonly TimeSpan WriteTimeout = TimeSpan.FromSeconds(10);
    public static readonly TimeSpan ClientIoTimeout = TimeSpan.FromSeconds(10);
    public static readonly TimeSpan HeartbeatInterval = TimeSpan.FromSeconds(5);
    public static readonly TimeSpan ReconnectConnectTimeout = TimeSpan.FromSeconds(2);
    public static readonly TimeSpan ReconnectDelay = TimeSpan.FromMilliseconds(250);
    public const int ReconnectAttempts = 3;
}
