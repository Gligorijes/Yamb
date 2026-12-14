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
        public StackPanel ActiveBadge = null!;
        public readonly Dictionary<(Column Column, Row Row), Button> Cells = new();
        public readonly Dictionary<BonusType, Dictionary<Column, TextBlock>> SectionTotals = new();
        public readonly Dictionary<Row, TextBlock> RowTotals = new();
        public readonly Dictionary<BonusType, TextBlock> SectionGrandTotals = new();
        public TextBlock TotalText = null!;
    }

    private readonly IGameService _gameService;
    private readonly IBotAdvisor _botAdvisor;
    private readonly Guid _gameId;
    private readonly Action _onExitToMenu;
    private readonly Action<int> _onGameOver;
    private readonly Action _onHelp;
    private readonly int _localPlayerIndex; // -1 = local hotseat/bot, 0/1 = LAN fixed seat
    private readonly Lan.LanSession? _lanSession;

    private readonly Brush _panelGradientBrush;
    private readonly Brush _borderBrush;
    private readonly Brush _borderStrongBrush;
    private readonly Brush _sheetFrameBrush;
    private readonly Brush _headerBandBrush;
    private readonly Brush _sumBandBrush;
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
    private readonly Dictionary<(int PlayerIndex, Column Column, Row Row), int> _availableMoves = new();
    private readonly List<StackPanel> _diceRows = new();
    private readonly Random _random = new();
    private readonly bool _autoCalculate = WpfSettings.AutoCalculate;

    private TextBlock? _statusProgress;
    private TextBlock? _statusRolls;
    private Button? _rollButton;
    private bool _layoutBuilt;
    private bool _gameOverHandled;

    private GameDto? _lastGame;
    private bool _busy;
    private bool _botRunning;
    private readonly CancellationTokenSource _botCts = new();
    private readonly System.Windows.Threading.DispatcherTimer? _lanPollTimer;

    private bool IsLan => _lanSession is not null;

    public GameView(
        IGameService gameService,
        IBotAdvisor botAdvisor,
        GameRuleset rules,
        Guid gameId,
        int localPlayerIndex,
        Lan.LanSession? lanSession,
        Action onExitToMenu,
        Action<int> onGameOver,
        Action onHelp)
    {
        InitializeComponent();
        _gameService = gameService;
        _botAdvisor = botAdvisor;
        _botAdvisor.Difficulty = WpfSettings.BotDifficulty;
        _rules = rules;
        _gameId = gameId;
        _localPlayerIndex = localPlayerIndex;
        _lanSession = lanSession;
        _onExitToMenu = onExitToMenu;
        _onGameOver = onGameOver;
        _onHelp = onHelp;

        if (IsLan)
        {
            _lanPollTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(900) };
            _lanPollTimer.Tick += async (_, _) => await PollLanAsync();
        }

        _panelGradientBrush = (Brush)FindResource("PanelGradientBrush");
        _borderBrush = (Brush)FindResource("BorderBrush");
        _borderStrongBrush = (Brush)FindResource("BorderStrongBrush");
        _sheetFrameBrush = (Brush)FindResource("SheetFrameBrush");
        _headerBandBrush = (Brush)FindResource("HeaderBandBrush");
        _sumBandBrush = (Brush)FindResource("SumBandBrush");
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
        await RefreshAsync();
        Keyboard.Focus(this);
        _lanPollTimer?.Start();
    }

    private async void OnUnloaded(object sender, RoutedEventArgs e)
    {
        _botCts.Cancel();
        _lanPollTimer?.Stop();
        if (_lanSession is not null)
        {
            try { await _lanSession.DisposeAsync(); } catch { }
        }
        Loaded -= OnLoaded;
        Unloaded -= OnUnloaded;
        PreviewKeyDown -= OnPreviewKeyDown;
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (PopupOverlay.Visibility == Visibility.Visible) return;

        if (e.Key is Key.R or Key.Space)
        {
            if (_rollButton?.IsEnabled == true)
            {
                OnRollClick(this, new RoutedEventArgs());
                e.Handled = true;
            }

            return;
        }

        int? dieIndex = e.Key switch
        {
            Key.D1 or Key.NumPad1 => 0,
            Key.D2 or Key.NumPad2 => 1,
            Key.D3 or Key.NumPad3 => 2,
            Key.D4 or Key.NumPad4 => 3,
            Key.D5 or Key.NumPad5 => 4,
            Key.D6 or Key.NumPad6 => 5,
            _ => null
        };

        if (dieIndex is int index)
        {
            var game = _lastGame;
            if (game is not null &&
                game.RollNumber >= 1 &&
                game.RollNumber < _rules.MaxRollsPerTurn &&
                index < game.Dice.Dice.Count)
            {
                _ = OnDieClick(game.CurrentPlayerIndex, index);
            }

            e.Handled = true;
            return;
        }

        if (e.Key == Key.Enter)
        {
            var game = _lastGame;
            if (game?.AnnouncedRow is { } row && game.RollNumber >= _rules.MaxRollsPerTurn)
            {
                _ = OnCellClick(game.CurrentPlayerIndex, Column.Announcement, row);
                e.Handled = true;
            }

            return;
        }

        if (e.Key == Key.F1)
        {
            _onHelp();
            e.Handled = true;
        }
    }

    private async void OnRollClick(object sender, RoutedEventArgs e)
    {
        var game = _lastGame;
        if (game is null || !IsLocalTurn(game)) return;
        await ExecuteAsync(async () =>
        {
            int playerIndex = game.CurrentPlayerIndex;

            var fresh = await _gameService.RollDiceAsync(_gameId, playerIndex);

            await AnimateRollAsync(playerIndex, fresh.Dice);
            await RefreshAsync(fresh);
        });
    }

    private async Task AnimateRollAsync(int playerIndex, DiceSetDto dice)
    {
        var row = _diceRows.ElementAtOrDefault(playerIndex);
        if (row is null) return;

        _diceViewSignatures.Remove(playerIndex);
        row.Children.Clear();
        GameSounds.Play(GameSound.Roll);

        var easeOut = new CubicEase { EasingMode = EasingMode.EaseOut };
        var fallEase = new QuarticEase { EasingMode = EasingMode.EaseIn };
        var bounceEase = new QuadraticEase { EasingMode = EasingMode.EaseOut };
        var settleEase = new QuadraticEase { EasingMode = EasingMode.EaseIn };

        for (int i = 0; i < dice.Dice.Count; i++)
        {
            var die = dice.Dice[i];
            var container = BuildRollingDie(i, die.Value, die.IsHeld);
            row.Children.Add(container);

            if (die.IsHeld || WpfSettings.ReduceMotion) continue;

            var transforms = (TransformGroup)container.RenderTransform;
            var translate = (TranslateTransform)transforms.Children[0];
            var scale = (ScaleTransform)transforms.Children[1];
            var rotate = (RotateTransform)transforms.Children[2];

            TimeSpan delay = UiAnimations.RollTime(i * UiAnimations.RollStaggerMilliseconds);
            TimeSpan fall = UiAnimations.RollTime(130);
            TimeSpan rebound = UiAnimations.RollTime(205);
            TimeSpan settle = UiAnimations.RollTime(UiAnimations.RollBaseMilliseconds);

            double startY = -15 - (i % 3) * 2;
            double startX = (_random.NextDouble() * 2 - 1) * 8;
            double startAngle = (_random.Next(2) == 0 ? -1 : 1) * (90 + _random.NextDouble() * 90);

            var drop = UiAnimations.AtDisplayRate(new DoubleAnimationUsingKeyFrames
            {
                BeginTime = delay,
                FillBehavior = FillBehavior.Stop
            });
            drop.KeyFrames.Add(new EasingDoubleKeyFrame(startY, TimeSpan.Zero));
            drop.KeyFrames.Add(new EasingDoubleKeyFrame(0, fall) { EasingFunction = fallEase });
            drop.KeyFrames.Add(new EasingDoubleKeyFrame(-4, rebound) { EasingFunction = bounceEase });
            drop.KeyFrames.Add(new EasingDoubleKeyFrame(0, settle) { EasingFunction = settleEase });
            translate.BeginAnimation(TranslateTransform.YProperty, drop);

            var scatter = UiAnimations.AtDisplayRate(new DoubleAnimation(startX, 0, UiAnimations.RollTime(UiAnimations.RollBaseMilliseconds))
            {
                BeginTime = delay,
                EasingFunction = easeOut,
                FillBehavior = FillBehavior.Stop
            });
            translate.BeginAnimation(TranslateTransform.XProperty, scatter);

            var spin = UiAnimations.AtDisplayRate(new DoubleAnimation(startAngle, 0, UiAnimations.RollTime(UiAnimations.RollBaseMilliseconds))
            {
                BeginTime = delay,
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut },
                FillBehavior = FillBehavior.Stop
            });
            rotate.BeginAnimation(RotateTransform.AngleProperty, spin);

            var squashX = UiAnimations.AtDisplayRate(new DoubleAnimationUsingKeyFrames
            {
                BeginTime = delay,
                FillBehavior = FillBehavior.Stop
            });
            squashX.KeyFrames.Add(new EasingDoubleKeyFrame(1, TimeSpan.Zero));
            squashX.KeyFrames.Add(new EasingDoubleKeyFrame(1.06, fall) { EasingFunction = bounceEase });
            squashX.KeyFrames.Add(new EasingDoubleKeyFrame(0.985, rebound) { EasingFunction = easeOut });
            squashX.KeyFrames.Add(new EasingDoubleKeyFrame(1, settle) { EasingFunction = easeOut });

            var squashY = UiAnimations.AtDisplayRate(new DoubleAnimationUsingKeyFrames
            {
                BeginTime = delay,
                FillBehavior = FillBehavior.Stop
            });
            squashY.KeyFrames.Add(new EasingDoubleKeyFrame(1, TimeSpan.Zero));
            squashY.KeyFrames.Add(new EasingDoubleKeyFrame(0.94, fall) { EasingFunction = bounceEase });
            squashY.KeyFrames.Add(new EasingDoubleKeyFrame(1.01, rebound) { EasingFunction = easeOut });
            squashY.KeyFrames.Add(new EasingDoubleKeyFrame(1, settle) { EasingFunction = easeOut });

            scale.BeginAnimation(ScaleTransform.ScaleXProperty, squashX);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, squashY);

            var opacity = UiAnimations.AtDisplayRate(new DoubleAnimation(0.45, 1, UiAnimations.RollTime(120))
            {
                BeginTime = delay,
                EasingFunction = easeOut,
                FillBehavior = FillBehavior.Stop
            });
            container.BeginAnimation(UIElement.OpacityProperty, opacity);
        }

        await Task.Delay(UiAnimations.RollDuration(dice.Dice.Count));
    }

    private FrameworkElement BuildRollingDie(int dieIndex, int value, bool held)
    {
        double size = WpfSettings.DieSize;
        var face = new Border
        {
            Width = size,
            Height = size,
            Background = _dieSurfaces[dieIndex % _dieSurfaces.Length],
            CornerRadius = new CornerRadius(size * 0.18),
            Effect = _dieShadow,
            Child = DiceVisuals.BuildFace(value, size, WpfSettings.FaceStyle)
        };

        var container = new Grid
        {
            Width = size,
            Height = size,
            Margin = new Thickness(4, 0, 4, 0),
            RenderTransformOrigin = new Point(0.5, 0.5),
            IsHitTestVisible = false
        };
        container.Children.Add(face);

        if (held)
        {
            container.Children.Add(new Border
            {
                BorderBrush = _accentBrush,
                BorderThickness = new Thickness(2.5),
                CornerRadius = new CornerRadius(size * 0.18),
                Background = _accentTintBrush
            });
        }

        var transforms = new TransformGroup();
        transforms.Children.Add(new TranslateTransform());
        transforms.Children.Add(new ScaleTransform(1, 1));
        transforms.Children.Add(new RotateTransform());
        container.RenderTransform = transforms;
        container.Opacity = held ? 0.55 : 1;
        return container;
    }

    private static Brush MakeDieSurface(Brush baseBrush)
    {
        if (baseBrush is not SolidColorBrush solid) return baseBrush;

        var gradient = new LinearGradientBrush
        {
            StartPoint = new Point(0.15, 0),
            EndPoint = new Point(0.85, 1)
        };
        gradient.GradientStops.Add(new GradientStop(Lighten(solid.Color, 0.16), 0));
        gradient.GradientStops.Add(new GradientStop(solid.Color, 0.52));
        gradient.GradientStops.Add(new GradientStop(Darken(solid.Color, 0.12), 1));
        gradient.Freeze();
        return gradient;
    }

    private static Color Lighten(Color color, double amount) => Color.FromRgb(
        (byte)Math.Round(color.R + (255 - color.R) * amount),
        (byte)Math.Round(color.G + (255 - color.G) * amount),
        (byte)Math.Round(color.B + (255 - color.B) * amount));

    private static Color Darken(Color color, double amount) => Color.FromRgb(
        (byte)Math.Round(color.R * (1 - amount)),
        (byte)Math.Round(color.G * (1 - amount)),
        (byte)Math.Round(color.B * (1 - amount)));

    private void OnMenuClick(object sender, RoutedEventArgs e)
    {
        ShowPopup(
            L("L.Game.PausedTitle"),
            L("L.Game.PausedText"),
            (L("L.Game.Yes"), () => { _botCts.Cancel(); HidePopup(); _onExitToMenu(); }),
            (L("L.Game.No"), HidePopup));
    }

    private async Task OnCellClick(int playerIndex, Column column, Row row)
    {
        var game = _lastGame;
        if (game is null || playerIndex != game.CurrentPlayerIndex || !IsLocalTurn(game)) return;

        await ExecuteAsync(async () =>
        {
            var sheet = game.Players[playerIndex].Scoresheet;
            if (sheet.Cells[column].TryGetValue(row, out var current) && current.HasValue) return;

            if (column == Column.Announcement && game.RollNumber == 1 && game.AnnouncedRow is null)
            {
                try
                {
                    await _gameService.AnnounceAsync(_gameId, playerIndex, row);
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
                var updated = await _gameService.WriteScoreAsync(_gameId, playerIndex, column, row);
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
                        }));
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
        if (_busy || game is null || game.IsGameOver) return;
        if (game.CurrentPlayerIndex != playerIndex) return;
        if (button.Tag is "filled") return;
        if (!_availableMoves.TryGetValue((playerIndex, column, row), out int score)) return;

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
            await _gameService.ToggleHoldAsync(_gameId, playerIndex, dieIndex);
            GameSounds.Play(GameSound.Hold);
            await RefreshAsync();
        });
    }

    private async Task ExecuteAsync(Func<Task> action)
    {
        if (_busy) return;
        _busy = true;
        try
        {
            await action();
        }
        catch (Exception ex)
        {
            MessageBox.Show(ErrorText.From(ex), Localization.Text("L.App.ErrorTitle"), MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            _busy = false;
        }
    }

    private bool IsLocalTurn(GameDto game)
    {
        if (game.Mode == GameMode.VersusComputer)
            return game.CurrentPlayerIndex == 0;
        if (IsLan)
            return game.CurrentPlayerIndex == _localPlayerIndex;
        return true; // hotseat: current player acts locally
    }

    private bool IsWaitingForRemote(GameDto game)
    {
        if (game.Mode == GameMode.VersusComputer)
            return game.CurrentPlayerIndex == 1;
        if (IsLan)
            return game.CurrentPlayerIndex != _localPlayerIndex;
        return false;
    }

    private static bool IsBotTurn(GameDto game) =>
        game.Mode == GameMode.VersusComputer && game.CurrentPlayerIndex == 1;

    private async Task RunBotTurnAsync()
    {
        if (_botRunning || _botCts.IsCancellationRequested) return;
        _botRunning = true;

        try
        {
            await Task.Delay(420, _botCts.Token);

            while (!_botCts.IsCancellationRequested)
            {
                var game = await _gameService.GetGameAsync(_gameId);
                if (game.IsGameOver || !IsBotTurn(game)) break;

                if (game.RollNumber == 0)
                {
                    var rolled = await _gameService.RollDiceAsync(_gameId, 1);
                    await AnimateBotRollAsync(rolled.Dice);
                    await RefreshAsync(rolled);
                    await TryBotAnnounceAsync(rolled);
                    await Task.Delay(480, _botCts.Token);
                    continue;
                }

                if (game.RollNumber < _rules.MaxRollsPerTurn)
                {
                    var moves = await _gameService.GetAvailableMovesAsync(_gameId, 1);
                    bool finishNow = await Task.Run(
                        () => _botAdvisor.ShouldFinishTurn(game, moves),
                        _botCts.Token);
                    if (finishNow)
                    {
                        var early = await Task.Run(
                            () => _botAdvisor.ChooseMove(game, moves),
                            _botCts.Token);
                        if (early is not null)
                        {
                            await _gameService.WriteScoreAsync(_gameId, 1, early.Column, early.Row);
                            GameSounds.Play(GameSound.Score);
                            await RefreshAsync();
                            PulseCell(1, early.Column, early.Row);
                            await Task.Delay(320, _botCts.Token);
                            continue;
                        }
                    }

                    var diceToToggle = await Task.Run(
                        () => _botAdvisor.ChooseDiceToHold(game, moves),
                        _botCts.Token);
                    foreach (int dieIndex in diceToToggle)
                        await _gameService.ToggleHoldAsync(_gameId, 1, dieIndex);

                    var rolled = await _gameService.RollDiceAsync(_gameId, 1);
                    await AnimateBotRollAsync(rolled.Dice);
                    await RefreshAsync(rolled);
                    await Task.Delay(480, _botCts.Token);
                    continue;
                }

                var finalMoves = await _gameService.GetAvailableMovesAsync(_gameId, 1);
                if (finalMoves.Count == 0 && game.Dice.Dice.Any(die => die.IsHeld))
                {
                    // A legacy save can reach the final roll with held dice and
                    // only the Hand column open. Release holds to reopen it.
                    for (int i = 0; i < game.Dice.Dice.Count; i++)
                        if (game.Dice.Dice[i].IsHeld)
                            await _gameService.ToggleHoldAsync(_gameId, 1, i);

                    game = await _gameService.GetGameAsync(_gameId);
                    await RefreshAsync(game);
                    finalMoves = await _gameService.GetAvailableMovesAsync(_gameId, 1);
                }

                var best = await Task.Run(
                    () => _botAdvisor.ChooseMove(game, finalMoves),
                    _botCts.Token);
                if (best is null)
                {
                    await Dispatcher.InvokeAsync(() =>
                    {
                        MessageBox.Show(
                            Window.GetWindow(this),
                            L("L.Game.BotNoMove"),
                            Localization.Text("L.App.ErrorTitle"),
                            MessageBoxButton.OK,
                            MessageBoxImage.Warning);
                    });
                    break;
                }

                await _gameService.WriteScoreAsync(_gameId, 1, best.Column, best.Row);
                GameSounds.Play(GameSound.Score);
                await RefreshAsync();
                await Task.Delay(320, _botCts.Token);
            }
        }
        catch (OperationCanceledException) when (_botCts.IsCancellationRequested)
        {
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            if (_botCts.IsCancellationRequested) return;
            MessageBox.Show(ErrorText.From(ex), Localization.Text("L.App.ErrorTitle"), MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            _botRunning = false;
        }
    }

    private async Task TryBotAnnounceAsync(GameDto game)
    {
        if (game.AnnouncedRow.HasValue || game.RollNumber == 0) return;

        var moves = await _gameService.GetAvailableMovesAsync(_gameId, 1);
        var candidates = await _gameService.GetAnnouncementCandidatesAsync(_gameId, 1);
        var row = await Task.Run(
            () => _botAdvisor.ChooseAnnouncement(game, moves, candidates),
            _botCts.Token);
        if (!row.HasValue) return;

        await _gameService.AnnounceAsync(_gameId, 1, row.Value);
        await RefreshAsync();
    }

    private async Task AnimateBotRollAsync(DiceSetDto dice)
    {
        await AnimateRollAsync(1, dice);
    }

    private async Task RefreshAsync(GameDto? knownGame = null)
    {
        var game = knownGame ?? await _gameService.GetGameAsync(_gameId);
        _lastGame = game;
        _diceCache[game.CurrentPlayerIndex] = game.Dice;

        _availableMoves.Clear();
        if (!game.IsGameOver && game.RollNumber > 0 && IsLocalTurn(game))
        {
            var moves = await _gameService.GetAvailableMovesAsync(_gameId, game.CurrentPlayerIndex);
            foreach (var move in moves)
            {
                _availableMoves[(game.CurrentPlayerIndex, move.Column, move.Row)] = move.PreviewScore;
            }
        }

        if (!_layoutBuilt)
        {
            BuildLayout(game);
            _layoutBuilt = true;
        }

        UpdateAll(game);

        if (game.IsGameOver)
        {
            _lanPollTimer?.Stop();
            await HandleGameOverAsync(game);
            return;
        }

        if (IsBotTurn(game)) _ = RunBotTurnAsync();
    }

    private int _lanPollFailures;
    private int _lanHostDisconnectTicks;

    private async Task PollLanAsync()
    {
        if (!IsLan || _busy || _gameOverHandled) return;

        if (_lanSession?.HostServer is { } hostServer)
        {
            if (!hostServer.IsGuestConnected)
            {
                _lanHostDisconnectTicks++;
                if (_lanHostDisconnectTicks >= 10)
                {
                    _lanPollTimer?.Stop();
                    MessageBox.Show(Window.GetWindow(this),
                        Localization.Text("L.Game.LanDisconnected"),
                        Localization.Text("L.New.LanErrorTitle"),
                        MessageBoxButton.OK,
                        MessageBoxImage.Warning);
                    _onExitToMenu();
                }
                return;
            }
            _lanHostDisconnectTicks = 0;
        }

        if (_lastGame is not null && IsLocalTurn(_lastGame)) return; // no need to poll on our turn
        try
        {
            await RefreshAsync();
            _lanPollFailures = 0;
        }
        catch (Exception ex) when (ex is IOException or System.Net.Sockets.SocketException or OperationCanceledException or InvalidOperationException)
        {
            if (_gameOverHandled) return;
            _lanPollFailures++;
            if (_lanPollFailures < 2) return; // transient glitch tolerance
            _lanPollTimer?.Stop();
            MessageBox.Show(Window.GetWindow(this),
                Localization.Text("L.Game.LanDisconnected"),
                Localization.Text("L.New.LanErrorTitle"),
                MessageBoxButton.OK, MessageBoxImage.Warning);
            _onExitToMenu();
        }
        catch (Exception ex)
        {
            // Unexpected error: show it but don't drop the session as "disconnected".
            if (_gameOverHandled) return;
            _lanPollTimer?.Stop();
            MessageBox.Show(Window.GetWindow(this),
                ErrorText.From(ex),
                Localization.Text("L.App.ErrorTitle"),
                MessageBoxButton.OK, MessageBoxImage.Warning);
            _lanPollTimer?.Start();
        }
    }

    private async Task HandleGameOverAsync(GameDto game)
    {
        if (_gameOverHandled) return;
        _gameOverHandled = true;
        _botCts.Cancel();

        bool lost = game.Players.Count > 1 && game.Result == GameResult.PlayerTwoWins;
        GameSounds.Play(lost ? GameSound.Lose : GameSound.Win);

        var message = new StringBuilder();
        foreach (var player in game.Players)
        {
            message.AppendLine(Localization.Format(
                "L.Game.PlayerResult",
                player.Name,
                player.Scoresheet.FinalScore ?? 0));
        }

        message.AppendLine();
        message.Append(game.Players.Count switch
        {
            2 => game.Result switch
            {
                GameResult.PlayerTwoWins => Localization.Format("L.Game.Winner", game.Players[1].Name),
                GameResult.Draw => L("L.Game.Draw"),
                _ => Localization.Format("L.Game.Winner", game.Players[0].Name)
            },
            _ => L("L.Game.SheetComplete")
        });

        try { await _gameService.DeleteGameAsync(_gameId); } catch { /* best effort */ }

        ShowPopup(L("L.Game.GameOver"), message.ToString(), (L("L.Game.Ok"), () =>
        {
            HidePopup();
            _onGameOver(game.Columns.Count);
        }));
    }

    private void ShowPopup(string title, string message, params (string Label, Action Handler)[] buttons)
    {
        PopupTitle.Text = title;
        PopupText.Text = message;
        PopupButtons.Children.Clear();

        foreach (var (label, handler) in buttons)
        {
            var button = new Button
            {
                Content = label,
                Style = (Style)FindResource("SmallButtonStyle"),
                Height = 36,
                MinWidth = 92,
                Margin = new Thickness(6, 0, 6, 0)
            };
            var action = handler;
            button.Click += (_, _) => action();
            PopupButtons.Children.Add(button);
        }

        AutomationProperties.SetAutomationId(PopupTitle, "PopupTitle");
        PopupOverlay.Visibility = Visibility.Visible;
        UiAnimations.FadeIn(PopupOverlay, 0.16);
        UiAnimations.PopIn(PopupPanel);
    }

    private void HidePopup()
    {
        PopupOverlay.Visibility = Visibility.Collapsed;
    }

}
