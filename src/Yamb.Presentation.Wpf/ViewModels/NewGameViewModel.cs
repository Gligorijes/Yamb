using Yamb.Application.DTOs;
using Yamb.Application.Models;
using Yamb.Domain.Aggregates;
using Yamb.Domain.Enums;
using Yamb.Domain.Exceptions;
using Yamb.Presentation.Wpf.Lan;

namespace Yamb.Presentation.Wpf.ViewModels;

public enum NewGameMode
{
    SinglePlayer,
    TwoPlayer,
    VersusComputer,
    Lan
}

public sealed class NewGameViewModel : ObservableObject
{
    public const int MaxStep = 3;

    private int _step = 1;
    private NewGameMode _mode = NewGameMode.SinglePlayer;
    private int _localPlayerCount = 2;
    private string _player1Name = string.Empty;
    private string _player2Name = string.Empty;
    private string _player3Name = string.Empty;
    private string _player4Name = string.Empty;
    private SheetVariant _variant = SheetVariant.Seven;
    private BotDifficulty _botDifficulty = WpfSettings.BotDifficulty;
    private bool _lanHost = true;
    private string _lanAddress = "192.168.1.2:7777";
    private string _lanPin = string.Empty;
    private string? _lastLanAddress;
    private bool _lanBusy;
    private string? _lanStatus;

    public int Step => _step;
    public bool IsFirstStep => _step <= 1;
    public bool IsLastStep => _step >= MaxStep;

    public NewGameMode Mode
    {
        get => _mode;
        set
        {
            if (!SetProperty(ref _mode, value)) return;
            OnPropertyChanged(nameof(IsLanMode));
            OnPropertyChanged(nameof(IsBotMode));
            OnPropertyChanged(nameof(IsLocalMode));
            OnPropertyChanged(nameof(NeedsSecondPlayer));
            OnPropertyChanged(nameof(ShowsPlayer2));
            OnPropertyChanged(nameof(ShowsPlayer3));
            OnPropertyChanged(nameof(ShowsPlayer4));
            OnPropertyChanged(nameof(Player2Enabled));
            OnPropertyChanged(nameof(Player2LabelKey));
            OnPropertyChanged(nameof(StartButtonResourceKey));
        }
    }

    public bool IsLanMode => Mode == NewGameMode.Lan;
    public bool IsBotMode => Mode == NewGameMode.VersusComputer;
    public bool IsLocalMode => Mode == NewGameMode.TwoPlayer;
    public bool NeedsSecondPlayer => Mode is NewGameMode.TwoPlayer or NewGameMode.VersusComputer;
    public bool ShowsPlayer2 => NeedsSecondPlayer;
    public bool ShowsPlayer3 => IsLocalMode && LocalPlayerCount >= 3;
    public bool ShowsPlayer4 => IsLocalMode && LocalPlayerCount >= 4;
    public bool Player2Enabled => NeedsSecondPlayer;
    public string Player2LabelKey => IsBotMode ? "L.New.BotName" : "L.New.Player2";

    public int LocalPlayerCount
    {
        get => _localPlayerCount;
        set
        {
            int clamped = Math.Clamp(value, 2, 4);
            if (!SetProperty(ref _localPlayerCount, clamped)) return;
            OnPropertyChanged(nameof(ShowsPlayer3));
            OnPropertyChanged(nameof(ShowsPlayer4));
        }
    }

    public string Player1Name
    {
        get => _player1Name;
        set => SetProperty(ref _player1Name, value ?? string.Empty);
    }

    public string Player2Name
    {
        get => _player2Name;
        set => SetProperty(ref _player2Name, value ?? string.Empty);
    }

    public string Player3Name
    {
        get => _player3Name;
        set => SetProperty(ref _player3Name, value ?? string.Empty);
    }

    public string Player4Name
    {
        get => _player4Name;
        set => SetProperty(ref _player4Name, value ?? string.Empty);
    }

    public SheetVariant Variant
    {
        get => _variant;
        set => SetProperty(ref _variant, value);
    }

    public BotDifficulty BotDifficulty
    {
        get => _botDifficulty;
        set => SetProperty(ref _botDifficulty, value);
    }

    public bool LanHost
    {
        get => _lanHost;
        set
        {
            if (!SetProperty(ref _lanHost, value)) return;
            OnPropertyChanged(nameof(IsLanJoin));
            OnPropertyChanged(nameof(LanAddressVisible));
            OnPropertyChanged(nameof(ShowCopyAddress));
            OnPropertyChanged(nameof(StartButtonResourceKey));
        }
    }

    public bool IsLanJoin => !LanHost;
    public bool LanAddressVisible => IsLanJoin;

    public string LanAddress
    {
        get => _lanAddress;
        set => SetProperty(ref _lanAddress, value ?? string.Empty);
    }

    public string LanPin
    {
        get => _lanPin;
        set => SetProperty(ref _lanPin, value ?? string.Empty);
    }

    public string? LastLanAddress
    {
        get => _lastLanAddress;
        private set
        {
            if (SetProperty(ref _lastLanAddress, value))
                OnPropertyChanged(nameof(ShowCopyAddress));
        }
    }

    public bool ShowCopyAddress => LanHost && !string.IsNullOrWhiteSpace(LastLanAddress);

    public bool LanBusy
    {
        get => _lanBusy;
        private set => SetProperty(ref _lanBusy, value);
    }

    public string? LanStatus
    {
        get => _lanStatus;
        private set
        {
            if (SetProperty(ref _lanStatus, value))
                OnPropertyChanged(nameof(ShowLanStatus));
        }
    }

    public bool ShowLanStatus => !string.IsNullOrWhiteSpace(LanStatus);

    public string StartButtonResourceKey =>
        IsLanMode ? (IsLanJoin ? "L.New.LanJoinStart" : "L.New.LanHostStart") : "L.New.Start";

    public void InitializeDefaultNames()
    {
        Player1Name = Localization.Text("L.New.DefaultPlayer1");
        Player2Name = Localization.Text("L.New.DefaultPlayer2");
        Player3Name = Localization.Text("L.New.DefaultPlayer3");
        Player4Name = Localization.Text("L.New.DefaultPlayer4");
    }

    /// <summary>Applies mode-specific default names and labels after the mode radio changes.</summary>
    public void ApplyModeDefaults()
    {
        if (ShowsPlayer2)
        {
            string defaultName = Localization.Text(IsBotMode ? "L.New.DefaultBot" : "L.New.DefaultPlayer2");
            string otherDefault = Localization.Text(IsBotMode ? "L.New.DefaultPlayer2" : "L.New.DefaultBot");
            string trimmed = Player2Name.Trim();
            if (trimmed.Length == 0 || trimmed == otherDefault)
                Player2Name = defaultName;
        }

        if (IsLanMode)
            Player1Name = Normalize(Player1Name, Localization.Text("L.New.DefaultPlayer1"));
    }

    public bool TryGoNext()
    {
        if (_step >= MaxStep) return false;
        _step++;
        OnPropertyChanged(nameof(Step));
        OnPropertyChanged(nameof(IsFirstStep));
        OnPropertyChanged(nameof(IsLastStep));
        return true;
    }

    public bool TryGoBack()
    {
        if (_step <= 1) return false;
        _step--;
        OnPropertyChanged(nameof(Step));
        OnPropertyChanged(nameof(IsFirstStep));
        OnPropertyChanged(nameof(IsLastStep));
        return true;
    }

    public void SyncDraft(
        string player1,
        string player2,
        string player3,
        string player4,
        string lanAddress,
        string lanPin,
        SheetVariant variant,
        bool lanHost,
        BotDifficulty botDifficulty,
        int localPlayerCount)
    {
        Player1Name = player1;
        Player2Name = player2;
        Player3Name = player3;
        Player4Name = player4;
        LanAddress = lanAddress;
        LanPin = lanPin;
        Variant = variant;
        LanHost = lanHost;
        BotDifficulty = botDifficulty;
        LocalPlayerCount = localPlayerCount;
    }

    public void SyncDraft(string player1, string player2, string lanAddress, string lanPin, SheetVariant variant, bool lanHost)
    {
        SyncDraft(player1, player2, Player3Name, Player4Name, lanAddress, lanPin, variant, lanHost, BotDifficulty, LocalPlayerCount);
    }

    /// <summary>
    /// Validates every active player name with the shared domain rule and
    /// returns a localized error message when any name is invalid.
    /// </summary>
    public bool TryValidateNames(out string? error)
    {
        error = null;
        var names = EffectiveNames();
        try
        {
            var normalized = names.Select(Player.NormalizeName).ToList();
            if (normalized.Distinct(StringComparer.OrdinalIgnoreCase).Count() != normalized.Count)
            {
                error = Localization.Text("L.Error.NameUnique");
                return false;
            }
        }
        catch (DomainException ex)
        {
            error = ErrorText.From(ex);
            return false;
        }

        return true;
    }

    private List<string> EffectiveNames()
    {
        var names = new List<string>
        {
            Normalize(Player1Name, Localization.Text("L.New.DefaultPlayer1"))
        };

        if (Mode == NewGameMode.TwoPlayer)
        {
            names.Add(Normalize(Player2Name, Localization.Text("L.New.DefaultPlayer2")));
            if (LocalPlayerCount >= 3)
                names.Add(Normalize(Player3Name, Localization.Text("L.New.DefaultPlayer3")));
            if (LocalPlayerCount >= 4)
                names.Add(Normalize(Player4Name, Localization.Text("L.New.DefaultPlayer4")));
        }
        else if (Mode == NewGameMode.VersusComputer)
        {
            names.Add(Normalize(Player2Name, Localization.Text("L.New.DefaultBot")));
        }

        return names;
    }

    public StartGameCommand? BuildStartCommand()
    {
        if (IsLanMode) return null;

        var mode = Mode switch
        {
            NewGameMode.VersusComputer => GameMode.VersusComputer,
            NewGameMode.TwoPlayer => GameMode.TwoPlayer,
            _ => GameMode.SinglePlayer
        };
        var names = EffectiveNames().Select(Player.NormalizeName).ToList();

        return new StartGameCommand(
            mode,
            names,
            Variant,
            WpfSettings.DiceCount,
            BotDifficulty: mode == GameMode.VersusComputer ? BotDifficulty : BotDifficulty.Hard);
    }

    public StartGameCommand BuildLanStartCommand(string guestName)
    {
        string myName = Player.NormalizeName(Normalize(Player1Name, Localization.Text("L.New.DefaultPlayer1")));
        string guest = Player.NormalizeName(Normalize(guestName, Localization.Text("L.New.DefaultPlayer2")));
        return new StartGameCommand(
            GameMode.Lan,
            new[] { myName, guest },
            Variant,
            WpfSettings.DiceCount);
    }

    public string NormalizedLanName =>
        Player.NormalizeName(Normalize(Player1Name, Localization.Text("L.New.DefaultPlayer1")));

    public string? NormalizedPin => string.IsNullOrWhiteSpace(LanPin) ? null : LanPin.Trim();

    public bool TryParseLanAddress(out string host, out int port) =>
        TryParseHostPort(LanAddress, out host, out port);

    public Task<IReadOnlyList<LanHostAdvertisement>> DiscoverLanHostsAsync(
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default) =>
        LanDiscoveryClient.DiscoverAsync(timeout ?? TimeSpan.FromMilliseconds(1700), cancellationToken);

    public void SetLanBusy(bool busy) => LanBusy = busy;

    public void SetLanStatus(string? text) => LanStatus = text;

    public void SetLastLanAddress(string? address) => LastLanAddress = address;

    public static bool TryParseHostPort(string value, out string host, out int port)
    {
        host = "";
        port = 0;
        if (string.IsNullOrWhiteSpace(value)) return false;
        string v = value.Trim();
        int idx = v.LastIndexOf(':');
        if (idx <= 0 || idx >= v.Length - 1) return false;
        host = v[..idx].Trim();
        return int.TryParse(v[(idx + 1)..], out port)
            && port > 0 && port <= 65535
            && host.Length > 0;
    }

    public static string Normalize(string value, string fallback)
    {
        var trimmed = (value ?? string.Empty).Trim();
        return trimmed.Length == 0 ? fallback : trimmed;
    }

    public static string LocalizeLanError(string message)
    {
        return message switch
        {
            "Invalid PIN." => Localization.Text("L.New.LanBadPin"),
            "Host authentication failed. Check the PIN." => Localization.Text("L.New.LanBadPin"),
            "Host rejected the connection." => Localization.Text("L.New.LanRejected"),
            "Incompatible client." => Localization.Text("L.New.LanIncompatible"),
            _ => message
        };
    }
}
