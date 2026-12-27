using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using Yamb.Application.DTOs;
using Yamb.Application.Exceptions;
using Yamb.Application.Interfaces;
using Yamb.Domain.Enums;
using Yamb.Domain.Exceptions;
using Yamb.Domain.Rules;
using Yamb.Presentation.Wpf.Lan;
using Yamb.Presentation.Wpf.ViewModels;

namespace Yamb.Presentation.Wpf.Views;

public partial class GameView : UserControl
{
    private readonly GameRuleset _rules;

    private static string ColumnHeader(Column column) => L($"L.Game.Column.{column}.Short");

    private static readonly Row[] Rows =
    {
        Row.Ones, Row.Twos, Row.Threes, Row.Fours, Row.Fives, Row.Sixes,
        Row.Max, Row.Min, Row.Straight, Row.ThreeOfAKind, Row.FullHouse,
        Row.FourOfAKind, Row.Yamb
    };

    private static readonly Row[] NumberRows =
    {
        Row.Ones, Row.Twos, Row.Threes, Row.Fours, Row.Fives, Row.Sixes
    };

    private static readonly Row[] CombinationRows =
    {
        Row.Straight, Row.ThreeOfAKind, Row.FullHouse, Row.FourOfAKind, Row.Yamb
    };

    private static readonly string[] DieNameKeys =
    {
        "L.Game.Die.Magenta", "L.Game.Die.Yellow", "L.Game.Die.Blue",
        "L.Game.Die.Green", "L.Game.Die.Red", "L.Game.Die.White"
    };

    private static string L(string key) => Localization.Text(key);

    private static string ColumnName(Column column) => L($"L.Game.Column.{column}.Name");

    private static string ColumnTooltip(Column column) => L($"L.Game.Column.{column}.Tooltip");

    private static string RowLabel(Row row) => L($"L.Game.Row.{row}");

    private static string RowTooltip(Row row) => L($"L.Game.Row.{row}.Tooltip");

    private static string DieName(int index) => L(DieNameKeys[index % DieNameKeys.Length]);

    private sealed class SheetView
    {
        public int PlayerIndex;
        public Border Card = null!;
        public TextBlock NameText = null!;
        public TextBlock AvatarText = null!;
        public FrameworkElement ActiveBadge = null!;
        public readonly Dictionary<(Column Column, Row Row), Button> Cells = new();
        public readonly Dictionary<BonusType, Dictionary<Column, TextBlock>> SectionTotals = new();
        public readonly Dictionary<Row, TextBlock> RowTotals = new();
        public readonly Dictionary<BonusType, TextBlock> SectionGrandTotals = new();
        public TextBlock TotalText = null!;
    }

    private readonly GameViewModel _viewModel;
    private readonly Action _onExitToMenu;
    private readonly Action<int> _onGameOver;
    private readonly Action<GameDto> _onRematch;
    private readonly Action<Guid, Lan.LanSession>? _onLanSwitch;
    private readonly Action _onHelp;
    private readonly Lan.LanSession? _lanSession;

    private readonly Brush _panelGradientBrush;
    private readonly Brush _borderBrush;
    private readonly Brush _borderStrongBrush;
    private readonly Brush _sheetFrameBrush;
    private readonly Brush _headerBandBrush;
    private readonly Brush _sumBandBrush;
    private readonly Brush _labelBrush;
    private readonly Brush _accentSoftBrush;
    private readonly Brush _textBrush;
    private readonly Brush _mutedBrush;
    private readonly Brush _accentBrush;
    private readonly Brush _accentTintBrush;
    private readonly Brush _blueBrush;
    private readonly Brush _greenBrush;
    private readonly Effect _dieShadow;
    private readonly Effect _cardShadow;
    private readonly Effect _accentGlow;
    private readonly Brush[] _dieBrushes;
    private readonly Brush[] _dieSurfaces;

    private readonly List<SheetView> _sheets = new();
    private IReadOnlyList<Column> _columns = Array.Empty<Column>();
    private readonly Dictionary<int, DiceSetDto> _diceCache = new();
    private readonly Dictionary<int, string> _diceViewSignatures = new();
    private readonly List<StackPanel> _diceRows = new();
    private readonly Random _random = new();
    private readonly bool _autoCalculate = WpfSettings.AutoCalculate;

    private TextBlock? _statusProgress;
    private TextBlock? _statusRolls;
    private TextBlock? _statusHint;
    private StackPanel? _standingsPanel;
    private Viewbox? _multiSheetHost;
    private Button? _rollButton;
    private (int PlayerIndex, Column Column, Row Row)? _selectedCell;
    private Action? _popupEscapeAction;
    private bool _layoutBuilt;
    private bool _preserveLanSession;
    private bool _lanGuestDisconnected;
    private readonly CancellationTokenSource _botCts = new();

    private Guid _gameId => _viewModel.GameId;
    private GameDto? _lastGame => _viewModel.Game;
    private bool IsLan => _viewModel.IsLan;

    public GameView(
        IGameService gameService,
        IBotAdvisor botAdvisor,
        GameRuleset rules,
        Guid gameId,
        int localPlayerIndex,
        Lan.LanSession? lanSession,
        Action onExitToMenu,
        Action<int> onGameOver,
        Action<GameDto> onRematch,
        Action<Guid, Lan.LanSession>? onLanSwitch,
        Action onHelp)
    {
        InitializeComponent();
        _rules = rules;
        _lanSession = lanSession;
        _onExitToMenu = onExitToMenu;
        _onGameOver = onGameOver;
        _onRematch = onRematch;
        _onLanSwitch = onLanSwitch;
        _onHelp = onHelp;

        _viewModel = new GameViewModel(
            gameService,
            botAdvisor,
            rules,
            gameId,
            localPlayerIndex,
            lanSession,
            lanRefreshAsync: () => RefreshAsync());

        _viewModel.ConfigureBotTurn(
            dice => AnimateRollAsync(1, dice),
            game => RefreshAsync(game),
            (column, row) => PulseCell(1, column, row),
            () => GameSounds.Play(GameSound.Score),
            OnBotNoMove);

        if (IsLan)
        {
            _viewModel.LanRematchStarting += newGameId =>
            {
                HidePopup();
                _preserveLanSession = true;
                _onLanSwitch?.Invoke(newGameId, _lanSession!);
            };
            _viewModel.LanConnectionLost += () =>
            {
                MessageBox.Show(
                    Window.GetWindow(this),
                    Localization.Text("L.Game.LanDisconnected"),
                    Localization.Text("L.New.LanErrorTitle"),
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                _onExitToMenu();
            };
            _viewModel.LanRematchFailed += ex => ShowPopup(
                Localization.Text("L.App.ErrorTitle"),
                ErrorText.From(ex),
                (L("L.Game.Ok"), HidePopup));
            _viewModel.LanRematchWaiting += () =>
            {
                if (TurnText is not null) TurnText.Text = L("L.Game.LanRematchWaiting");
                if (_statusRolls is not null) _statusRolls.Text = L("L.Game.LanRematchWaiting");
            };
            _viewModel.LanGuestConnectionChanged += () =>
            {
                _lanGuestDisconnected = _viewModel.IsLanGuestDisconnected;
                if (_lastGame is not null && !_lastGame.IsGameOver)
                    UpdateAll(_lastGame);
            };
            _lanGuestDisconnected = _viewModel.IsLanGuestDisconnected;
        }

        _panelGradientBrush = (Brush)FindResource("PanelGradientBrush");
        _borderBrush = (Brush)FindResource("BorderBrush");
        _borderStrongBrush = (Brush)FindResource("BorderStrongBrush");
        _sheetFrameBrush = (Brush)FindResource("SheetFrameBrush");
        _headerBandBrush = (Brush)FindResource("HeaderBandBrush");
        _sumBandBrush = (Brush)FindResource("SumBandBrush");
        _labelBrush = (Brush)FindResource("LabelBrush");
        _accentSoftBrush = (Brush)FindResource("AccentSoftBrush");
        _textBrush = (Brush)FindResource("TextBrush");
        _mutedBrush = (Brush)FindResource("MutedTextBrush");
        _accentBrush = (Brush)FindResource("AccentBrush");
        _accentTintBrush = MakeAccentTint(_accentBrush);
        _blueBrush = (Brush)FindResource("BlueBrush");
        _greenBrush = (Brush)FindResource("GreenBrush");
        _dieShadow = (Effect)FindResource("DieShadow");
        _cardShadow = (Effect)FindResource("CardShadow");
        _accentGlow = (Effect)FindResource("AccentGlow");
        _dieBrushes = new[]
        {
            (Brush)FindResource("DieMagentaBrush"),
            (Brush)FindResource("DieYellowBrush"),
            (Brush)FindResource("DieBlueBrush"),
            (Brush)FindResource("DieGreenBrush"),
            (Brush)FindResource("DieRedBrush"),
            (Brush)FindResource("DieWhiteBrush")
        };
        _dieSurfaces = _dieBrushes.Select(MakeDieSurface).ToArray();

        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        PreviewKeyDown += OnPreviewKeyDown;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        try
        {
            await RefreshAsync();
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                Window.GetWindow(this),
                ErrorText.From(ex),
                Localization.Text("L.App.ErrorTitle"),
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            _onExitToMenu();
            return;
        }

        Keyboard.Focus(this);
        _viewModel.StartLan();
    }

    private async void OnUnloaded(object sender, RoutedEventArgs e)
    {
        _viewModel.IsUnloaded = true;
        _botCts.Cancel();
        _viewModel.DeactivateLan();
        if (_lanSession is not null && !_preserveLanSession)
        {
            try { await _lanSession.DisposeAsync(); }
            catch (Exception ex) { AppLog.Write("LAN session cleanup", ex); }
        }
        Loaded -= OnLoaded;
        Unloaded -= OnUnloaded;
        PreviewKeyDown -= OnPreviewKeyDown;
    }

    private async void OnRollClick(object sender, RoutedEventArgs e)
    {
        var game = _lastGame;
        if (game is null || !IsLocalTurn(game)) return;
        await ExecuteAsync(async () =>
        {
            int playerIndex = game.CurrentPlayerIndex;
            var fresh = await _viewModel.RollDiceAsync(playerIndex);
            await AnimateRollAsync(playerIndex, fresh.Dice);
            await RefreshAsync(fresh);
        });
    }

    private async Task OnCellClick(int playerIndex, Column column, Row row)
    {
        var game = _lastGame;
        if (game is null || playerIndex != game.CurrentPlayerIndex || !IsLocalTurn(game)) return;

        var sheet = game.Players[playerIndex].Scoresheet;
        if (sheet.Cells[column].TryGetValue(row, out var current) && current.HasValue) return;

        bool isAnnounce = column == Column.Announcement && game.RollNumber == 1 && game.AnnouncedRow is null;
        await CommitCellAsync(playerIndex, column, row, isAnnounce);
    }

    private async Task CommitCellAsync(int playerIndex, Column column, Row row, bool isAnnounce)
    {
        await ExecuteAsync(async () =>
        {
            if (isAnnounce)
            {
                try
                {
                    await _viewModel.AnnounceAsync(playerIndex, row);
                    GameSounds.Play(GameSound.Score);
                    await RefreshAsync();
                    PulseCell(playerIndex, column, row);
                }
                catch (DomainException ex)
                {
                    ShowPopup(Localization.Text("L.App.ErrorTitle"), ErrorText.From(ex), (L("L.Game.Ok"), HidePopup));
                }

                return;
            }

            try
            {
                var updated = await _viewModel.WriteScoreAsync(playerIndex, column, row);
                bool scoredYamb = row == Row.Yamb
                    && updated.Players[playerIndex].Scoresheet.Cells[column].TryGetValue(Row.Yamb, out var yambScore)
                    && yambScore > 0;
                GameSounds.Play(scoredYamb ? GameSound.Yamb : GameSound.Score);

                if (column == Column.Hand && row == Row.Yamb)
                {
                    ShowPopup(
                        L("L.Game.HandYambTitle"),
                        L("L.Game.HandYambText"),
                        (L("L.Game.Continue"), () =>
                        {
                            HidePopup();
                            _ = ContinueAfterHandYambAsync(playerIndex, column, row);
                        }
                    ));
                    return;
                }

                await RefreshAsync();
                PulseCell(playerIndex, column, row);
            }
            catch (DomainException ex)
            {
                ShowPopup(Localization.Text("L.App.ErrorTitle"), ErrorText.From(ex), (L("L.Game.Ok"), HidePopup));
            }
        });
    }

    private async Task ContinueAfterHandYambAsync(int playerIndex, Column column, Row row)
    {
        await ExecuteAsync(async () =>
        {
            await RefreshAsync();
            PulseCell(playerIndex, column, row);
        });
    }

    private void ShowPreview(int playerIndex, Column column, Row row, Button button)
    {
        var game = _lastGame;
        if (_viewModel.IsBusy || game is null || game.IsGameOver) return;
        if (game.CurrentPlayerIndex != playerIndex) return;
        if (button.Tag is "filled") return;
        if (!_viewModel.TryGetPreview(playerIndex, column, row, out int score)) return;

        button.Content = score.ToString();
    }

    private static void HidePreview(Button button)
    {
        if (button.Tag is "filled") return;
        button.Content = "";
    }

    private void PulseCell(int playerIndex, Column column, Row row)
    {
        if (playerIndex < _sheets.Count && _sheets[playerIndex].Cells.TryGetValue((column, row), out var cell))
        {
            UiAnimations.Pulse(cell);
        }
    }

    private async Task OnDieClick(int playerIndex, int dieIndex)
    {
        var game = _lastGame;
        if (game is null || playerIndex != game.CurrentPlayerIndex || !IsLocalTurn(game)) return;
        if (game.RollNumber < 1 || game.RollNumber >= _rules.MaxRollsPerTurn) return;

        await ExecuteAsync(async () =>
        {
            await _viewModel.ToggleHoldAsync(playerIndex, dieIndex);
            GameSounds.Play(GameSound.Hold);
            await RefreshAsync();
        });
    }

    private async Task ExecuteAsync(Func<Task> action)
    {
        if (!_viewModel.TryBeginBusy()) return;
        try
        {
            await action();
        }
        catch (LanRequestOutcomeUnknownException ex)
        {
            // The host may have applied the move before the connection dropped.
            // Refresh authoritative state and report it inline instead of a popup.
            if (IsLan && _lanSession?.Connection is not null &&
                !_viewModel.GameOverHandled && await _viewModel.TryResyncAsync())
            {
                if (_statusHint is not null)
                    _statusHint.Text = Localization.Text("L.Game.LanOutcomeUnknown");
                return;
            }
            MessageBox.Show(ErrorText.From(ex), Localization.Text("L.App.ErrorTitle"), MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        catch (Exception ex)
        {
            MessageBox.Show(ErrorText.From(ex), Localization.Text("L.App.ErrorTitle"), MessageBoxButton.OK, MessageBoxImage.Warning);
            if (IsLan && _lanSession?.Connection is not null && !_viewModel.GameOverHandled)
                await _viewModel.TryResyncAsync();
        }
        finally
        {
            _viewModel.EndBusy();
        }
    }

    private async Task RefreshAsync(GameDto? knownGame = null)
    {
        var game = await _viewModel.RefreshGameAsync(knownGame);
        _diceCache[game.CurrentPlayerIndex] = game.Dice;

        if (!_layoutBuilt)
        {
            BuildLayout(game);
            _layoutBuilt = true;
        }

        UpdateAll(game);

        if (game.IsGameOver)
        {
            await HandleGameOverAsync(game);
            return;
        }

        if (GameSession.IsBotTurn(game)) _ = RunBotTurnAsync();
    }

    private bool IsLocalTurn(GameDto game) => _viewModel.IsLocalTurn(game);

    private bool IsWaitingForRemote(GameDto game) => _viewModel.IsWaitingForRemote(game);

    private async Task RunBotTurnAsync()
    {
        if (_viewModel.IsBotTurnRunning || _botCts.IsCancellationRequested) return;
        try
        {
            await _viewModel.RunBotTurnAsync(_botCts.Token);
        }
        catch (OperationCanceledException) when (_botCts.IsCancellationRequested)
        {
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            if (_botCts.IsCancellationRequested) return;
            MessageBox.Show(Window.GetWindow(this), ErrorText.From(ex), Localization.Text("L.App.ErrorTitle"), MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void OnBotNoMove()
    {
        _ = Dispatcher.InvokeAsync(() =>
        {
            MessageBox.Show(
                Window.GetWindow(this),
                L("L.Game.BotNoMove"),
                Localization.Text("L.App.ErrorTitle"),
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        });
    }

    private void BeginLanRematch()
    {
        if (_lanSession is null) return;
        _ = _viewModel.RequestLanRematchAsync();
    }
}
