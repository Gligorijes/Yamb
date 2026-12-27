using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Windows;
using System.Windows.Controls;
using Yamb.Application.DTOs;
using Yamb.Application.Interfaces;
using Yamb.Application.Models;
using Yamb.Domain.Enums;
using Yamb.Presentation.Wpf.Lan;
using Yamb.Presentation.Wpf.ViewModels;

namespace Yamb.Presentation.Wpf.Views;

public partial class NewGameView : UserControl
{
    private readonly IGameService _gameService;
    private readonly NewGameViewModel _viewModel = new();
    private readonly Action<StartGameCommand> _onStart;
    private readonly Action<IGameService, Guid, int, LanSession> _onLanReady;
    private readonly Action _onBack;
    private CancellationTokenSource? _lanCts;
    private CancellationTokenSource? _lanDiscoveryCts;
    private LanSession? _pendingSession;
    private readonly List<LanHostAdvertisement> _discoveredHosts = new();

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
        _viewModel.InitializeDefaultNames();
        Player1Box.Text = _viewModel.Player1Name;
        Player2Box.Text = _viewModel.Player2Name;
        Player3Box.Text = _viewModel.Player3Name;
        Player4Box.Text = _viewModel.Player4Name;
        _viewModel.BotDifficulty = WpfSettings.BotDifficulty;
        ApplyModeUi();
        UpdateStep();
        Unloaded += (_, _) =>
        {
            CancelLan();
            CancelLanDiscovery();
        };
    }

    private void OnModeChanged(object sender, RoutedEventArgs e)
    {
        if (Player2Group is null || BotRadio is null || LanRadio is null || TwoRadio is null) return;
        if (LocalCountPanel is null || BotDifficultyPanel is null) return;

        SyncDraftFromControls();
        _viewModel.Mode = BotRadio.IsChecked == true
            ? NewGameMode.VersusComputer
            : LanRadio.IsChecked == true
                ? NewGameMode.Lan
                : TwoRadio.IsChecked == true
                    ? NewGameMode.TwoPlayer
                    : NewGameMode.SinglePlayer;
        _viewModel.ApplyModeDefaults();
        ApplyModeUi();
        if (sender is RadioButton radio && radio.IsChecked == true)
            UiAnimations.PopIn(radio, 0.18);
    }

    private void OnPlayerCountChanged(object sender, RoutedEventArgs e)
    {
        if (Player2Group is null) return;
        _viewModel.LocalPlayerCount = SelectedLocalPlayerCount();
        ApplyModeUi();
    }

    private int SelectedLocalPlayerCount()
    {
        if (Players4Radio?.IsChecked == true) return 4;
        if (Players3Radio?.IsChecked == true) return 3;
        return 2;
    }

    private void OnBotDifficultyChanged(object sender, RoutedEventArgs e)
    {
        if (Player2Group is null) return;
        _viewModel.BotDifficulty = SelectedBotDifficulty();
        UpdateBotDifficultyHint();
    }

    private BotDifficulty SelectedBotDifficulty()
    {
        if (BotMasterRadio?.IsChecked == true) return BotDifficulty.Master;
        if (BotExpertRadio?.IsChecked == true) return BotDifficulty.Expert;
        if (BotNormalRadio?.IsChecked == true) return BotDifficulty.Normal;
        return BotDifficulty.Hard;
    }

    private void UpdateBotDifficultyHint()
    {
        if (BotDifficultyHint is null) return;
        string key = _viewModel.BotDifficulty switch
        {
            BotDifficulty.Normal => "L.New.BotNormalHint",
            BotDifficulty.Expert => "L.New.BotExpertHint",
            BotDifficulty.Master => "L.New.BotMasterHint",
            _ => "L.New.BotHardHint"
        };
        BotDifficultyHint.Text = Localization.Text(key);
    }

    private void ApplyModeUi()
    {
        Player2Label.SetResourceReference(TextBlock.TextProperty, _viewModel.Player2LabelKey);
        Player2Group.Visibility = _viewModel.ShowsPlayer2 ? Visibility.Visible : Visibility.Collapsed;
        Player3Group.Visibility = _viewModel.ShowsPlayer3 ? Visibility.Visible : Visibility.Collapsed;
        Player4Group.Visibility = _viewModel.ShowsPlayer4 ? Visibility.Visible : Visibility.Collapsed;
        LocalCountPanel.Visibility = _viewModel.IsLocalMode ? Visibility.Visible : Visibility.Collapsed;
        BotDifficultyPanel.Visibility = _viewModel.IsBotMode ? Visibility.Visible : Visibility.Collapsed;
        LanGroup.Visibility = _viewModel.IsLanMode ? Visibility.Visible : Visibility.Collapsed;

        Player2Box.Text = _viewModel.Player2Name;
        Player3Box.Text = _viewModel.Player3Name;
        Player4Box.Text = _viewModel.Player4Name;
        Player2Box.IsEnabled = _viewModel.Player2Enabled;

        Players2Radio.IsChecked = _viewModel.LocalPlayerCount == 2;
        Players3Radio.IsChecked = _viewModel.LocalPlayerCount == 3;
        Players4Radio.IsChecked = _viewModel.LocalPlayerCount == 4;

        BotNormalRadio.IsChecked = _viewModel.BotDifficulty == BotDifficulty.Normal;
        BotHardRadio.IsChecked = _viewModel.BotDifficulty == BotDifficulty.Hard;
        BotExpertRadio.IsChecked = _viewModel.BotDifficulty == BotDifficulty.Expert;
        BotMasterRadio.IsChecked = _viewModel.BotDifficulty == BotDifficulty.Master;
        UpdateBotDifficultyHint();

        if (_viewModel.IsLanMode)
            Player1Box.Text = _viewModel.Player1Name;
        UpdateLanUi();
    }

    private void OnLanRoleChanged(object sender, RoutedEventArgs e)
    {
        if (LanAddressBox is null) return;
        _viewModel.LanHost = LanJoinRadio?.IsChecked != true;
        UpdateLanUi();
    }

    private void UpdateLanUi()
    {
        if (LanAddressLabel is null || LanAddressBox is null) return;
        LanAddressLabel.Visibility = _viewModel.LanAddressVisible ? Visibility.Visible : Visibility.Collapsed;
        LanAddressBox.Visibility = _viewModel.LanAddressVisible ? Visibility.Visible : Visibility.Collapsed;
        if (LanDiscoverButton is not null)
            LanDiscoverButton.Visibility = _viewModel.IsLanJoin ? Visibility.Visible : Visibility.Collapsed;
        if (!_viewModel.IsLanJoin && LanHostsCombo is not null)
            LanHostsCombo.Visibility = Visibility.Collapsed;
        if (CopyLanAddressButton is not null)
            CopyLanAddressButton.Visibility = _viewModel.ShowCopyAddress ? Visibility.Visible : Visibility.Collapsed;
        StartButton.SetResourceReference(ContentControl.ContentProperty, _viewModel.StartButtonResourceKey);
    }

    private async void OnLanDiscoverClick(object sender, RoutedEventArgs e)
    {
        CancelLanDiscovery();
        _lanDiscoveryCts = new CancellationTokenSource();
        var ct = _lanDiscoveryCts.Token;
        LanDiscoverButton.IsEnabled = false;
        _discoveredHosts.Clear();
        LanHostsCombo.Items.Clear();
        LanHostsCombo.Visibility = Visibility.Collapsed;
        ShowLanStatus(Localization.Text("L.New.LanSearching"));
        try
        {
            var hosts = await _viewModel.DiscoverLanHostsAsync(cancellationToken: ct);
            if (ct.IsCancellationRequested) return;
            if (hosts.Count == 0)
            {
                ShowLanStatus(Localization.Text("L.New.LanNoHosts"));
                return;
            }

            _discoveredHosts.AddRange(hosts);
            foreach (var host in hosts) LanHostsCombo.Items.Add(host.Display);
            LanHostsCombo.Visibility = Visibility.Visible;
            if (hosts.Count == 1)
                LanHostsCombo.SelectedIndex = 0;
            else
                ShowLanStatus(Localization.Text("L.New.LanPickHost"));
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            ShowLanStatus(ErrorText.From(ex));
        }
        finally
        {
            if (LanDiscoverButton is not null) LanDiscoverButton.IsEnabled = StartButton.IsEnabled;
        }
    }

    private void OnLanHostSelected(object sender, SelectionChangedEventArgs e)
    {
        if (LanHostsCombo is null || LanAddressBox is null) return;
        int index = LanHostsCombo.SelectedIndex;
        if (index < 0 || index >= _discoveredHosts.Count) return;
        var host = _discoveredHosts[index];
        LanAddressBox.Text = host.AddressText;
        _viewModel.LanAddress = host.AddressText;
        ShowLanStatus(host.Display);
    }

    private void CancelLanDiscovery()
    {
        _lanDiscoveryCts?.Cancel();
        _lanDiscoveryCts?.Dispose();
        _lanDiscoveryCts = null;
    }

    private void OnCopyLanAddressClick(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_viewModel.LastLanAddress)) return;
        try
        {
            Clipboard.SetText(_viewModel.LastLanAddress);
            ShowLanStatus(Localization.Format("L.New.LanCopied", _viewModel.LastLanAddress));
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.ExternalException or InvalidOperationException or System.Threading.ThreadStateException)
        {
            AppLog.Write("Copy LAN address", ex);
        }
    }

    private void OnNextClick(object sender, RoutedEventArgs e)
    {
        SyncDraftFromControls();
        if (_viewModel.TryGoNext())
            UpdateStep();
    }

    private void OnBackStepClick(object sender, RoutedEventArgs e)
    {
        if (!_viewModel.TryGoBack())
        {
            _onBack();
            return;
        }

        UpdateStep();
    }

    private void UpdateStep()
    {
        int step = _viewModel.Step;
        StepOnePanel.Visibility = step == 1 ? Visibility.Visible : Visibility.Collapsed;
        StepTwoPanel.Visibility = step == 2 ? Visibility.Visible : Visibility.Collapsed;
        StepThreePanel.Visibility = step == 3 ? Visibility.Visible : Visibility.Collapsed;

        var activePanel = step switch
        {
            1 => StepOnePanel,
            2 => StepTwoPanel,
            _ => StepThreePanel
        };
        UiAnimations.SlideIn(activePanel);

        StepText.Text = Localization.Format("L.New.StepCount", step);
        BackButton.SetResourceReference(
            ContentControl.ContentProperty,
            _viewModel.IsFirstStep ? "L.New.Back" : "L.New.Previous");
        NextButton.Visibility = !_viewModel.IsLastStep ? Visibility.Visible : Visibility.Collapsed;
        StartButton.Visibility = _viewModel.IsLastStep ? Visibility.Visible : Visibility.Collapsed;

        if (_viewModel.IsLastStep)
            ApplyModeUi();
    }

    private void SyncDraftFromControls()
    {
        if (Player1Box is null) return;
        _viewModel.SyncDraft(
            Player1Box.Text,
            Player2Box.Text,
            Player3Box.Text,
            Player4Box.Text,
            LanAddressBox.Text ?? string.Empty,
            LanPinBox.Text,
            GetSelectedVariant(),
            LanHostRadio.IsChecked != false,
            SelectedBotDifficulty(),
            SelectedLocalPlayerCount());
    }

    private async void OnStartClick(object sender, RoutedEventArgs e)
    {
        SyncDraftFromControls();
        if (!_viewModel.TryValidateNames(out string? error))
        {
            MessageBox.Show(
                Window.GetWindow(this),
                error,
                Localization.Text("L.App.ErrorTitle"),
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            return;
        }

        if (_viewModel.IsLanMode)
        {
            await StartLanAsync();
            return;
        }

        var command = _viewModel.BuildStartCommand();
        if (command is not null)
            _onStart(command);
    }

    private async Task StartLanAsync()
    {
        CancelLan();
        _lanCts = new CancellationTokenSource();
        var ct = _lanCts.Token;
        SetLanBusy(true);
        try
        {
            string myName = _viewModel.NormalizedLanName;
            string? pin = _viewModel.NormalizedPin;
            bool host = _viewModel.LanHost;

            if (host)
            {
                var server = new LanHostServer(
                    _gameService,
                    myName,
                    pin,
                    async join =>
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
                    },
                    System.IO.Path.Combine(WpfSettings.DataDirectory, "logs", "lan.jsonl"));

                bool serverHandedOff = false;
                try
                {
                    server.Start();
                    string address = GetLocalIpv4() + ":" + server.Port;
                    _viewModel.SetLastLanAddress(address);
                    UpdateLanUi();
                    ShowLanStatus(
                        Localization.Format("L.New.LanWaiting", address) +
                        Environment.NewLine +
                        Localization.Format("L.New.LanVerificationCode", server.CertificateCode));

                    string guestName = await server.GuestHello.WaitAsync(ct);

                    var command = _viewModel.BuildLanStartCommand(guestName);
                    var game = await _gameService.StartGameAsync(command);
                    server.SetGame(game.Id);
                    _pendingSession = new LanSession(_gameService, game.Id, 0, server, null);

                    ShowLanStatus(Localization.Text("L.New.LanConnected"));
                    serverHandedOff = true;
                    _onLanReady(_gameService, game.Id, 0, _pendingSession);
                    _pendingSession = null;
                }
                finally
                {
                    if (!serverHandedOff)
                    {
                        try { await server.DisposeAsync(); }
                        catch (Exception ex) { AppLog.Write("LAN host cleanup", ex); }
                    }
                }
            }
            else
            {
                if (!_viewModel.TryParseLanAddress(out string hostIp, out int port))
                {
                    MessageBox.Show(Window.GetWindow(this),
                        Localization.Text("L.New.LanBadAddress"),
                        Localization.Text("L.New.LanErrorTitle"),
                        MessageBoxButton.OK,
                        MessageBoxImage.Warning);
                    return;
                }

                ShowLanStatus(Localization.Format("L.New.LanConnecting", $"{hostIp}:{port}"));
                var (connection, welcome) = await LanClientConnection.ConnectAsync(hostIp, port, myName, pin, ct);
                if (string.IsNullOrEmpty(pin))
                {
                    var verify = MessageBox.Show(
                        Window.GetWindow(this),
                        Localization.Format("L.New.LanConfirmHost", welcome.HostFingerprint ?? "?"),
                        Localization.Text("L.New.LanConfirmHostTitle"),
                        MessageBoxButton.YesNo,
                        MessageBoxImage.Question);
                    if (verify != MessageBoxResult.Yes)
                    {
                        await connection.DisposeAsync();
                        return;
                    }
                }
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
            await DisposePendingSessionAsync();
        }
        catch (Exception ex)
        {
            await DisposePendingSessionAsync();
            MessageBox.Show(Window.GetWindow(this), ErrorText.From(ex),
                Localization.Text("L.New.LanErrorTitle"),
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
        finally
        {
            HideLanStatus();
            SetLanBusy(false);
        }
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
        _viewModel.SetLanBusy(busy);
        StartButton.IsEnabled = !busy;
        BackButton.IsEnabled = !busy;
        NextButton.IsEnabled = !busy;
        LanHostRadio.IsEnabled = !busy;
        LanJoinRadio.IsEnabled = !busy;
        LanAddressBox.IsEnabled = !busy;
        if (LanDiscoverButton is not null) LanDiscoverButton.IsEnabled = !busy;
    }

    private void ShowLanStatus(string text)
    {
        _viewModel.SetLanStatus(text);
        UpdateLanStatusUi();
    }

    private void HideLanStatus()
    {
        _viewModel.SetLanStatus(null);
        UpdateLanStatusUi();
    }

    private void UpdateLanStatusUi()
    {
        if (LanStatusText is null) return;
        LanStatusText.Text = _viewModel.LanStatus ?? string.Empty;
        LanStatusText.Visibility = _viewModel.ShowLanStatus ? Visibility.Visible : Visibility.Collapsed;
    }

    private static string GetLocalIpv4()
    {
        try
        {
            var candidates = NetworkInterface.GetAllNetworkInterfaces()
                .Where(nic => nic.OperationalStatus == OperationalStatus.Up &&
                    nic.NetworkInterfaceType is not NetworkInterfaceType.Loopback and
                    not NetworkInterfaceType.Tunnel)
                .SelectMany(nic => nic.GetIPProperties().UnicastAddresses)
                .Where(address => address.Address.AddressFamily == AddressFamily.InterNetwork &&
                    !IPAddress.IsLoopback(address.Address))
                .Select(address => address.Address.ToString())
                .Distinct()
                .ToList();

            if (candidates.Count > 0)
            {
                static bool IsPrivateLan(string address)
                {
                    if (address.StartsWith("192.168.", StringComparison.Ordinal) ||
                        address.StartsWith("10.", StringComparison.Ordinal))
                        return true;
                    if (!IPAddress.TryParse(address, out var parsed)) return false;
                    byte[] bytes = parsed.GetAddressBytes();
                    return bytes.Length == 4 && bytes[0] == 172 && bytes[1] is >= 16 and <= 31;
                }

                return candidates.FirstOrDefault(IsPrivateLan) ?? candidates[0];
            }
        }
        catch (Exception ex) when (ex is NetworkInformationException or PlatformNotSupportedException)
        {
            AppLog.Write("LAN address lookup", ex);
        }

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
}
