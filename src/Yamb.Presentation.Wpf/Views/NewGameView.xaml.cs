using System.Net;
using System.Net.Sockets;
using System.Windows;
using System.Windows.Controls;
using Yamb.Application.DTOs;
using Yamb.Application.Interfaces;
using Yamb.Domain.Enums;
using Yamb.Presentation.Wpf.Lan;

namespace Yamb.Presentation.Wpf.Views;

public partial class NewGameView : UserControl
{
    private readonly IGameService _gameService;
    private readonly Action<StartGameCommand> _onStart;
    private readonly Action<IGameService, Guid, int, LanSession> _onLanReady;
    private readonly Action _onBack;
    private int _step = 1;
    private CancellationTokenSource? _lanCts;
    private LanSession? _pendingSession;

    public NewGameView(
        IGameService gameService,
        Action<StartGameCommand> onStart,
        Action<IGameService, Guid, int, LanSession> onLanReady,
        Action onBack)
    {
        InitializeComponent();
        _gameService = gameService;
        _onStart = onStart;
        _onLanReady = onLanReady;
        _onBack = onBack;
        Player1Box.Text = Localization.Text("L.New.DefaultPlayer1");
        Player2Box.Text = Localization.Text("L.New.DefaultPlayer2");
        UpdateStep();
        Unloaded += (_, _) => CancelLan();
    }

    private void OnModeChanged(object sender, RoutedEventArgs e)
    {
        if (Player2Group is null) return;
        bool botMode = BotRadio.IsChecked == true;
        bool lanMode = LanRadio.IsChecked == true;
        bool twoPlayers = TwoRadio.IsChecked == true || botMode || lanMode;

        Player2Label.Text = Localization.Text(botMode ? "L.New.BotName" : "L.New.Player2");
        Player2Group.Visibility = (TwoRadio.IsChecked == true || botMode) ? Visibility.Visible : Visibility.Collapsed;
        LanGroup.Visibility = lanMode ? Visibility.Visible : Visibility.Collapsed;

        if (twoPlayers && !lanMode)
        {
            string defaultName = Localization.Text(botMode ? "L.New.DefaultBot" : "L.New.DefaultPlayer2");
            string otherDefault = Localization.Text(botMode ? "L.New.DefaultPlayer2" : "L.New.DefaultBot");
            if (Player2Box.Text.Trim().Length == 0 || Player2Box.Text.Trim() == otherDefault)
                Player2Box.Text = defaultName;
        }
        Player2Box.IsEnabled = TwoRadio.IsChecked == true || botMode;

        if (lanMode)
        {
            Player1Box.Text = Normalize(Player1Box.Text, Localization.Text("L.New.DefaultPlayer1"));
            UpdateLanUi();
        }

        if (sender is RadioButton radio && radio.IsChecked == true)
            UiAnimations.PopIn(radio, 0.18);
    }

    private string? _lastLanAddress;

    private void OnLanRoleChanged(object sender, RoutedEventArgs e)
    {
        if (LanAddressBox is null) return;
        UpdateLanUi();
    }

    private void UpdateLanUi()
    {
        bool join = LanJoinRadio.IsChecked == true;
        LanAddressLabel.Visibility = join ? Visibility.Visible : Visibility.Collapsed;
        LanAddressBox.Visibility = join ? Visibility.Visible : Visibility.Collapsed;
        CopyLanAddressButton.Visibility = (!join && !string.IsNullOrWhiteSpace(_lastLanAddress)) ? Visibility.Visible : Visibility.Collapsed;
        StartButton.Content = Localization.Text(join ? "L.New.LanJoinStart" : "L.New.LanHostStart");
    }

    private void OnCopyLanAddressClick(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_lastLanAddress)) return;
        try
        {
            Clipboard.SetText(_lastLanAddress);
            ShowLanStatus(Localization.Format("L.New.LanCopied", _lastLanAddress));
        }
        catch
        {
            // clipboard can fail if unavailable; ignore
        }
    }

    private void OnNextClick(object sender, RoutedEventArgs e)
    {
        if (_step >= 3) return;
        _step++;
        UpdateStep();
    }

    private void OnBackStepClick(object sender, RoutedEventArgs e)
    {
        if (_step <= 1)
        {
            _onBack();
            return;
        }

        _step--;
        UpdateStep();
    }

    private void UpdateStep()
    {
        StepOnePanel.Visibility = _step == 1 ? Visibility.Visible : Visibility.Collapsed;
        StepTwoPanel.Visibility = _step == 2 ? Visibility.Visible : Visibility.Collapsed;
        StepThreePanel.Visibility = _step == 3 ? Visibility.Visible : Visibility.Collapsed;

        var activePanel = _step switch
        {
            1 => StepOnePanel,
            2 => StepTwoPanel,
            _ => StepThreePanel
        };
        UiAnimations.SlideIn(activePanel);

        StepText.Text = Localization.Format("L.New.StepCount", _step);
        BackButton.Content = Localization.Text(_step == 1 ? "L.New.Back" : "L.New.Previous");
        NextButton.Visibility = _step < 3 ? Visibility.Visible : Visibility.Collapsed;
        StartButton.Visibility = _step == 3 ? Visibility.Visible : Visibility.Collapsed;

        if (_step == 3)
        {
            OnModeChanged(this, new RoutedEventArgs());
        }
    }

    private async void OnStartClick(object sender, RoutedEventArgs e)
    {
        if (LanRadio.IsChecked == true)
        {
            await StartLanAsync();
            return;
        }

        bool botMode = BotRadio.IsChecked == true;
        var mode = botMode
            ? GameMode.VersusComputer
            : TwoRadio.IsChecked == true
                ? GameMode.TwoPlayer
                : GameMode.SinglePlayer;

        var names = new List<string>
        {
            Normalize(Player1Box.Text, Localization.Text("L.New.DefaultPlayer1"))
        };
        if (mode is GameMode.TwoPlayer or GameMode.VersusComputer)
        {
            names.Add(Normalize(
                Player2Box.Text,
                Localization.Text(botMode ? "L.New.DefaultBot" : "L.New.DefaultPlayer2")));
        }

        _onStart(new StartGameCommand(mode, names, GetSelectedVariant(), WpfSettings.DiceCount));
    }

    private async Task StartLanAsync()
    {
        CancelLan();
        _lanCts = new CancellationTokenSource();
        var ct = _lanCts.Token;
        SetLanBusy(true);
        try
        {
            string myName = Normalize(Player1Box.Text, Localization.Text("L.New.DefaultPlayer1"));
            string? pin = string.IsNullOrWhiteSpace(LanPinBox.Text) ? null : LanPinBox.Text.Trim();
            bool host = LanHostRadio.IsChecked == true;

            if (host)
            {
                var server = new LanHostServer(_gameService, myName, pin, async join =>
                {
                    return await Dispatcher.InvokeAsync(() =>
                    {
                        var result = MessageBox.Show(Window.GetWindow(this),
                            Localization.Format("L.New.LanJoinRequestBody", join.GuestName),
                            Localization.Text("L.New.LanJoinRequestTitle"),
                            MessageBoxButton.YesNo,
                            MessageBoxImage.Question);
                        return result == MessageBoxResult.Yes;
                    }).Task;
                });
                server.Start();
                string address = GetLocalIpv4() + ":" + server.Port;
                _lastLanAddress = address;
                CopyLanAddressButton.Visibility = Visibility.Visible;
                ShowLanStatus(Localization.Format("L.New.LanWaiting", address, ""));

                string guestName = await server.GuestHello.WaitAsync(ct);

                var command = new StartGameCommand(
                    GameMode.Lan,
                    new[] { myName, Normalize(guestName, Localization.Text("L.New.DefaultPlayer2")) },
                    GetSelectedVariant(),
                    WpfSettings.DiceCount);

                var game = await _gameService.StartGameAsync(command);
                server.SetGame(game.Id);
                _pendingSession = new LanSession(_gameService, game.Id, 0, server, null);

                ShowLanStatus(Localization.Text("L.New.LanConnected"));
                _onLanReady(_gameService, game.Id, 0, _pendingSession);
                _pendingSession = null;
            }
            else
            {
                string address = (LanAddressBox.Text ?? "").Trim();
                if (!TryParseHostPort(address, out string hostIp, out int port))
                {
                    MessageBox.Show(Window.GetWindow(this),
                        Localization.Text("L.New.LanBadAddress"),
                        Localization.Text("L.New.LanErrorTitle"),
                        MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }

                ShowLanStatus(Localization.Format("L.New.LanConnecting", $"{hostIp}:{port}"));
                var (connection, welcome) = await LanClientConnection.ConnectAsync(hostIp, port, myName, pin, ct);
                var remote = new RemoteGameService(connection);
                var session = new LanSession(remote, welcome.GameId, welcome.PlayerIndex, null, connection);
                _pendingSession = session;
                ShowLanStatus(Localization.Text("L.New.LanConnected"));
                _onLanReady(remote, welcome.GameId, welcome.PlayerIndex, session);
                _pendingSession = null;
            }
        }
        catch (OperationCanceledException)
        {
            // cancelled
        }
        catch (Exception ex)
        {
            await DisposePendingSessionAsync();
            MessageBox.Show(Window.GetWindow(this), LocalizeLanError(ex.Message),
                Localization.Text("L.New.LanErrorTitle"),
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            HideLanStatus();
            SetLanBusy(false);
        }
    }

    private static string LocalizeLanError(string message)
    {
        return message switch
        {
            "Invalid PIN." => Localization.Text("L.New.LanBadPin"),
            "Host rejected the connection." => Localization.Text("L.New.LanRejected"),
            "Incompatible client." => Localization.Text("L.New.LanErrorTitle") + ": " + message,
            _ => message
        };
    }

    private async Task DisposePendingSessionAsync()
    {
        if (_pendingSession is not null)
        {
            var s = _pendingSession;
            _pendingSession = null;
            await s.DisposeAsync();
        }
    }

    private void CancelLan()
    {
        _lanCts?.Cancel();
        _lanCts?.Dispose();
        _lanCts = null;
    }

    private void SetLanBusy(bool busy)
    {
        StartButton.IsEnabled = !busy;
        BackButton.IsEnabled = !busy;
        NextButton.IsEnabled = !busy;
        LanHostRadio.IsEnabled = !busy;
        LanJoinRadio.IsEnabled = !busy;
        LanAddressBox.IsEnabled = !busy;
    }

    private void ShowLanStatus(string text)
    {
        LanStatusText.Text = text;
        LanStatusText.Visibility = Visibility.Visible;
    }

    private void HideLanStatus()
    {
        if (LanStatusText is null) return;
        LanStatusText.Visibility = Visibility.Collapsed;
    }

    private static bool TryParseHostPort(string value, out string host, out int port)
    {
        host = "";
        port = 0;
        if (string.IsNullOrWhiteSpace(value)) return false;
        string v = value.Trim();
        int idx = v.LastIndexOf(':');
        if (idx <= 0 || idx >= v.Length - 1) return false;
        host = v[..idx].Trim();
        return int.TryParse(v[(idx + 1)..], out port) && port > 0 && port <= 65535 && host.Length > 0;
    }

    private static string GetLocalIpv4()
    {
        try
        {
            using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, 0);
            socket.Connect("8.8.8.8", 65530);
            if (socket.LocalEndPoint is IPEndPoint ep)
                return ep.Address.ToString();
        }
        catch
        {
        }

        try
        {
            var name = Dns.GetHostName();
            var ip = Dns.GetHostAddresses(name)
                .FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a));
            if (ip is not null) return ip.ToString();
        }
        catch
        {
        }

        return "127.0.0.1";
    }

    private SheetVariant GetSelectedVariant()
    {
        if (ColumnFourRadio.IsChecked == true) return SheetVariant.Four;
        if (ColumnFiveRadio.IsChecked == true) return SheetVariant.Five;
        if (ColumnSixRadio.IsChecked == true) return SheetVariant.Six;
        if (ColumnEightRadio.IsChecked == true) return SheetVariant.Eight;
        if (ColumnNineRadio.IsChecked == true) return SheetVariant.Nine;
        if (ColumnTenRadio.IsChecked == true) return SheetVariant.Ten;
        return SheetVariant.Seven;
    }

    private static string Normalize(string value, string fallback)
    {
        var trimmed = value.Trim();
        return trimmed.Length == 0 ? fallback : trimmed;
    }
}
