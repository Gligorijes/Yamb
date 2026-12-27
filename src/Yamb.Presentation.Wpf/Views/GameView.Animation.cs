using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using Yamb.Application.DTOs;

namespace Yamb.Presentation.Wpf.Views;

public partial class GameView : UserControl
{
    private async Task AnimateRollAsync(int playerIndex, DiceSetDto dice)
    {
        int trayIndex = _diceRows.Count == 1 ? 0 : playerIndex;
        var row = _diceRows.ElementAtOrDefault(trayIndex);
        if (row is null) return;

        _diceViewSignatures.Remove(trayIndex);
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
}
