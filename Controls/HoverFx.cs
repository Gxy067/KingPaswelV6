using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace KingPaswel.Controls;

/// <summary>
/// Smooth GPU-composited hover animations (lift, slide, crisp accent rim highlight)
/// with zero DropShadowEffect offscreen bitmap overhead so scrolling &amp; live charts stay 60fps.
/// </summary>
public static class HoverFx
{
    private static readonly CubicEase EaseOut = CreateEase();
    private static readonly Color DefaultRestBorder = Color.FromRgb(38, 41, 56);
    private static readonly Color DiscordHoverColor = Color.FromRgb(114, 137, 255);
    private static readonly Duration FastEnter = new(TimeSpan.FromMilliseconds(130));
    private static readonly Duration FastLeave = new(TimeSpan.FromMilliseconds(160));

    private static CubicEase CreateEase()
    {
        var e = new CubicEase { EasingMode = EasingMode.EaseOut };
        e.Freeze();
        return e;
    }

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

        if (b.Tag is not Brush)
            b.Tag = b.BorderBrush; // remember original resting border brush

        var tt = b.RenderTransform as TranslateTransform;
        if (tt == null)
        {
            tt = new TranslateTransform(0, 0);
            b.RenderTransform = tt;
        }

        if (mode == "row")
            tt.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(4, FastEnter) { EasingFunction = EaseOut });
        else if (mode == "chip")
            tt.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-2.0, FastEnter) { EasingFunction = EaseOut });
        else if (mode == "discord")
            tt.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-2.0, FastEnter) { EasingFunction = EaseOut });
        else // "card"
            tt.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(-2.5, FastEnter) { EasingFunction = EaseOut });

        var origColor = (b.BorderBrush as SolidColorBrush)?.Color ?? DefaultRestBorder;
        Color target = mode == "discord" ? DiscordHoverColor : KingPaswel.Services.AppSettingsService.CurrentTheme.Main;
        if (origColor != target)
        {
            var hoverBrush = new SolidColorBrush(origColor);
            b.BorderBrush = hoverBrush;
            hoverBrush.BeginAnimation(SolidColorBrush.ColorProperty, new ColorAnimation(target, FastEnter) { EasingFunction = EaseOut });
        }
    }

    private static void Border_MouseLeave(object sender, MouseEventArgs e)
    {
        if (sender is not Border b) return;

        if (b.RenderTransform is TranslateTransform tt)
        {
            if (tt.X != 0)
                tt.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0, FastLeave) { EasingFunction = EaseOut });
            if (tt.Y != 0)
                tt.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, FastLeave) { EasingFunction = EaseOut });
        }

        if (b.Tag is SolidColorBrush orig)
        {
            var cur = (b.BorderBrush as SolidColorBrush)?.Color ?? orig.Color;
            if (cur == orig.Color)
            {
                b.BorderBrush = orig;
                return;
            }
            var animBrush = new SolidColorBrush(cur);
            b.BorderBrush = animBrush;
            var anim = new ColorAnimation(orig.Color, FastLeave) { EasingFunction = EaseOut };
            anim.Completed += (_, _) => b.BorderBrush = orig;
            animBrush.BeginAnimation(SolidColorBrush.ColorProperty, anim);
        }
    }

    /// <summary>
    /// Attaches lightweight GPU-composited hover lift + accent rim highlight for dynamically generated
    /// tweak/profile cards whose resting border color changes based on IsAppliedOnMachine / HasPendingChange.
    /// </summary>
    public static void AttachDynamicCard(Border card, Func<Color> getRestBorderColor, bool liftMore = false)
    {
        card.RenderTransform = new TranslateTransform(0, 0);
        card.MouseEnter += (_, _) =>
        {
            var tt = (TranslateTransform)card.RenderTransform;
            tt.BeginAnimation(TranslateTransform.YProperty,
                new DoubleAnimation(liftMore ? -2.5 : -1.5, FastEnter) { EasingFunction = EaseOut });

            var cur = (card.BorderBrush as SolidColorBrush)?.Color ?? getRestBorderColor();
            var target = KingPaswel.Services.AppSettingsService.CurrentTheme.Main;
            if (cur != target)
            {
                var b = new SolidColorBrush(cur);
                card.BorderBrush = b;
                b.BeginAnimation(SolidColorBrush.ColorProperty,
                    new ColorAnimation(target, FastEnter) { EasingFunction = EaseOut });
            }
        };
        card.MouseLeave += (_, _) =>
        {
            var tt = (TranslateTransform)card.RenderTransform;
            tt.BeginAnimation(TranslateTransform.YProperty,
                new DoubleAnimation(0, FastLeave) { EasingFunction = EaseOut });

            var rest = getRestBorderColor();
            var cur = (card.BorderBrush as SolidColorBrush)?.Color ?? rest;
            if (cur != rest)
            {
                var b = new SolidColorBrush(cur);
                card.BorderBrush = b;
                var anim = new ColorAnimation(rest, FastLeave) { EasingFunction = EaseOut };
                anim.Completed += (_, _) =>
                {
                    var frozen = new SolidColorBrush(rest);
                    frozen.Freeze();
                    card.BorderBrush = frozen;
                };
                b.BeginAnimation(SolidColorBrush.ColorProperty, anim);
            }
        };
    }
}
