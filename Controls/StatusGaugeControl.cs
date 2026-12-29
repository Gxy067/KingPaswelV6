using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace KingPaswel.Controls;

public class StatusGaugeControl : FrameworkElement
{
    public static readonly DependencyProperty ValueProperty =
        DependencyProperty.Register(nameof(Value), typeof(int), typeof(StatusGaugeControl),
            new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty MaximumProperty =
        DependencyProperty.Register(nameof(Maximum), typeof(int), typeof(StatusGaugeControl),
            new FrameworkPropertyMetadata(42, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty LabelProperty =
        DependencyProperty.Register(nameof(Label), typeof(string), typeof(StatusGaugeControl),
            new FrameworkPropertyMetadata("active", FrameworkPropertyMetadataOptions.AffectsRender));

    public int Value { get => (int)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public int Maximum { get => (int)GetValue(MaximumProperty); set => SetValue(MaximumProperty, value); }
    public string Label { get => (string)GetValue(LabelProperty); set => SetValue(LabelProperty, value); }

    private static FontFamily DisplayFf => Application.Current?.Resources["DisplayFont"] as FontFamily
        ?? new(new Uri("pack://application:,,,/KingPaswel;component/"), "Assets/Fonts/#Prompt");
    private static readonly FontFamily MonoFf = new(new Uri("pack://application:,,,/KingPaswel;component/"), "Assets/Fonts/#JetBrains Mono");

    private static readonly Typeface UiBold = new(DisplayFf, FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
    private static readonly Typeface MonoTf = new(MonoFf, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

    protected override void OnRender(DrawingContext dc)
    {
        double size = Math.Min(ActualWidth, ActualHeight);
        if (size < 40) return;
        double cx = ActualWidth / 2.0, cy = ActualHeight / 2.0;
        var center = new Point(cx, cy);
        double outerR = size * 0.46;

        var th = KingPaswel.Services.AppSettingsService.CurrentTheme;
        // Soft accent halo
        dc.DrawEllipse(new RadialGradientBrush(Color.FromArgb(35, th.Main.R, th.Main.G, th.Main.B), Color.FromArgb(0, th.Main.R, th.Main.G, th.Main.B)),
            null, center, outerR * 1.12, outerR * 1.12);

        // Dark track ring
        dc.DrawEllipse(new RadialGradientBrush(Color.FromRgb(22, 24, 32), Color.FromRgb(11, 12, 17)),
            new Pen(new SolidColorBrush(Color.FromRgb(42, 45, 60)), 1.5), center, outerR, outerR);

        // 48 fine ticks
        double frac = Maximum > 0 ? Math.Clamp((double)Value / Maximum, 0, 1) : 0;
        int lit = (int)Math.Round(frac * 48);
        double tOut = outerR * 0.89;
        double tIn = outerR * 0.79;
        for (int i = 0; i < 48; i++)
        {
            double rad = (i * (360.0 / 48.0) - 90.0) * Math.PI / 180.0;
            bool active = i < lit;
            var pen = new Pen(new SolidColorBrush(active ? th.Light : Color.FromArgb(75, 100, 106, 130)), active ? 1.8 : 1.0);
            dc.DrawLine(pen,
                new Point(cx + Math.Cos(rad) * tIn, cy + Math.Sin(rad) * tIn),
                new Point(cx + Math.Cos(rad) * tOut, cy + Math.Sin(rad) * tOut));
        }

        // Accent glowing arc
        double arcR = outerR * 0.90;
        if (frac > 0.01)
        {
            double startDeg = -90.0;
            double endDeg = -90.0 + Math.Min(359.5, frac * 360.0);
            double sr = startDeg * Math.PI / 180.0;
            double er = endDeg * Math.PI / 180.0;
            var sp = new Point(cx + Math.Cos(sr) * arcR, cy + Math.Sin(sr) * arcR);
            var ep = new Point(cx + Math.Cos(er) * arcR, cy + Math.Sin(er) * arcR);
            var geom = new StreamGeometry();
            using (var ctx = geom.Open())
            {
                ctx.BeginFigure(sp, false, false);
                ctx.ArcTo(ep, new Size(arcR, arcR), 0, endDeg - startDeg > 180, SweepDirection.Clockwise, true, false);
            }
            geom.Freeze();
            var grad = new LinearGradientBrush(th.Light, th.Dark, new Point(0, 0), new Point(1, 1));
            dc.DrawGeometry(null, new Pen(new SolidColorBrush(Color.FromArgb(70, th.Main.R, th.Main.G, th.Main.B)), 7.0) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, geom);
            dc.DrawGeometry(null, new Pen(grad, 3.2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, geom);

            dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(95, th.Main.R, th.Main.G, th.Main.B)), null, ep, 6.8, 6.8);
            dc.DrawEllipse(Brushes.White, new Pen(new SolidColorBrush(th.Main), 1.4), ep, 3.6, 3.6);
        }

        // Inner glass core
        dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(12, 13, 18)),
            new Pen(new SolidColorBrush(Color.FromArgb(80, 75, 80, 100)), 1.0), center, outerR * 0.67, outerR * 0.67);

        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var numFt = new FormattedText(Value.ToString(), CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            UiBold, Math.Max(20, size * 0.23), Brushes.White, dpi);
        dc.DrawText(numFt, new Point(cx - numFt.Width / 2.0, cy - numFt.Height * 0.68));

        var lblFt = new FormattedText(Label.ToUpperInvariant(), CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            MonoTf, Math.Max(9, size * 0.075), new SolidColorBrush(th.Light), dpi);
        dc.DrawText(lblFt, new Point(cx - lblFt.Width / 2.0, cy + size * 0.07));
    }
}
