using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;

namespace KingPaswel.Controls;

/// <summary>
/// Smooth reusable hover animations (lift, slide, amber rim glow, drop shadow bloom)
/// that work safely on any Border without sharing or mutating frozen XAML brushes.
/// </summary>
public static class HoverFx
{
    public static readonly DependencyProperty ModeProperty =
        DependencyProperty.RegisterAttached("Mode", typeof(string), typeof(HoverFx),
            new PropertyMetadata(null, OnModeChanged));

    public static void SetMode(DependencyObject obj, string value) => obj.SetValue(ModeProperty, value);
    public static string GetMode(DependencyObject obj) => (string)obj.GetValue(ModeProperty);

    private static void OnModeChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not Border border) return;
        border.MouseEnter -= Border_MouseEnter;
        border.MouseLeave -= Border_MouseLeave;
        if (string.IsNullOrWhiteSpace(e.NewValue as string)) return;

        if (border.RenderTransform is not TranslateTransform)
            border.RenderTransform = new TranslateTransform(0, 0);

        border.MouseEnter += Border_MouseEnter;
        border.MouseLeave += Border_MouseLeave;
    }

    private static void Border_MouseEnter(object sender, MouseEventArgs e)
    {
        if (sender is not Border b) return;
        string mode = GetMode(b) ?? "card";
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };

        if (b.Tag is not Brush)
            b.Tag = b.BorderBrush; // remember original resting border brush

        var tt = b.RenderTransform as TranslateTransform ?? new TranslateTransform();
        b.RenderTransform = tt;

        if (mode == "row")
        {
            tt.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(4, TimeSpan.FromMilliseconds(140)) { EasingFunction = ease });
            ApplyGlow(b, 12, 0.20);
        }
        else if (mode == "chip")
        {
            tt.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-2.5, TimeSpan.FromMilliseconds(130)) { EasingFunction = ease });
            ApplyGlow(b, 12, 0.28);
        }
        else if (mode == "discord")
        {
            tt.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-2, TimeSpan.FromMilliseconds(150)) { EasingFunction = ease });
            ApplyGlow(b, 18, 0.36, Color.FromRgb(88, 101, 242));
        }
        else // "card"
        {
            tt.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-3, TimeSpan.FromMilliseconds(160)) { EasingFunction = ease });
            ApplyGlow(b, 18, 0.26);
        }

        var origColor = (b.BorderBrush as SolidColorBrush)?.Color ?? Color.FromRgb(38, 41, 56);
        var hoverBrush = new SolidColorBrush(origColor);
        b.BorderBrush = hoverBrush;
        Color target = mode == "discord" ? Color.FromRgb(114, 137, 255) : KingPaswel.Services.AppSettingsService.CurrentTheme.Main;
        hoverBrush.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(target, TimeSpan.FromMilliseconds(150)) { EasingFunction = ease });
    }

    private static void Border_MouseLeave(object sender, MouseEventArgs e)
    {
        if (sender is not Border b) return;
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };

        if (b.RenderTransform is TranslateTransform tt)
        {
            tt.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(160)) { EasingFunction = ease });
            tt.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease });
        }

        if (b.Effect is DropShadowEffect fx)
        {
            fx.BeginAnimation(DropShadowEffect.BlurRadiusProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(200)) { EasingFunction = ease });
            fx.BeginAnimation(DropShadowEffect.OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(200)) { EasingFunction = ease });
        }

        if (b.Tag is SolidColorBrush orig)
        {
            var cur = (b.BorderBrush as SolidColorBrush)?.Color ?? orig.Color;
            var animBrush = new SolidColorBrush(cur);
            b.BorderBrush = animBrush;
            var anim = new ColorAnimation(orig.Color, TimeSpan.FromMilliseconds(180)) { EasingFunction = ease };
            anim.Completed += (_, _) => b.BorderBrush = orig;
            animBrush.BeginAnimation(SolidColorBrush.ColorProperty, anim);
        }
    }

    private static void ApplyGlow(Border b, double blur, double opacity, Color? color = null)
    {
        var c = color ?? KingPaswel.Services.AppSettingsService.CurrentTheme.Main;
        if (b.Effect is not DropShadowEffect fx)
        {
            fx = new DropShadowEffect { Color = c, BlurRadius = 0, ShadowDepth = 0, Opacity = 0 };
            b.Effect = fx;
        }
        else
        {
            fx.Color = c;
        }
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        fx.BeginAnimation(DropShadowEffect.BlurRadiusProperty, new DoubleAnimation(blur, TimeSpan.FromMilliseconds(170)) { EasingFunction = ease });
        fx.BeginAnimation(DropShadowEffect.OpacityProperty, new DoubleAnimation(opacity, TimeSpan.FromMilliseconds(170)) { EasingFunction = ease });
    }

    /// <summary>
    /// Attaches hover lift + glow for dynamically generated tweak/profile cards
    /// whose resting border color changes based on IsAppliedOnMachine / HasPendingChange.
    /// </summary>
    public static void AttachDynamicCard(Border card, Func<Color> getRestBorderColor, bool liftMore = false)
    {
        card.RenderTransform = new TranslateTransform(0, 0);
        card.MouseEnter += (_, _) =>
        {
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            var tt = (TranslateTransform)card.RenderTransform;
            tt.BeginAnimation(TranslateTransform.YProperty,
                new DoubleAnimation(liftMore ? -3.0 : -2.0, TimeSpan.FromMilliseconds(140)) { EasingFunction = ease });
            ApplyGlow(card, liftMore ? 20 : 14, liftMore ? 0.30 : 0.24);

            var cur = (card.BorderBrush as SolidColorBrush)?.Color ?? getRestBorderColor();
            var b = new SolidColorBrush(cur);
            card.BorderBrush = b;
            b.BeginAnimation(SolidColorBrush.ColorProperty,
                new ColorAnimation(KingPaswel.Services.AppSettingsService.CurrentTheme.Main, TimeSpan.FromMilliseconds(130)) { EasingFunction = ease });
        };
        card.MouseLeave += (_, _) =>
        {
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            var tt = (TranslateTransform)card.RenderTransform;
            tt.BeginAnimation(TranslateTransform.YProperty,
                new DoubleAnimation(0, TimeSpan.FromMilliseconds(170)) { EasingFunction = ease });

            if (card.Effect is DropShadowEffect fx)
            {
                fx.BeginAnimation(DropShadowEffect.BlurRadiusProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(190)) { EasingFunction = ease });
                fx.BeginAnimation(DropShadowEffect.OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(190)) { EasingFunction = ease });
            }

            var rest = getRestBorderColor();
            var cur = (card.BorderBrush as SolidColorBrush)?.Color ?? rest;
            var b = new SolidColorBrush(cur);
            card.BorderBrush = b;
            b.BeginAnimation(SolidColorBrush.ColorProperty,
                new ColorAnimation(rest, TimeSpan.FromMilliseconds(170)) { EasingFunction = ease });
        };
    }
}
