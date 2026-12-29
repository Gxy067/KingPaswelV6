using System.Windows;
using System.Windows.Media;

namespace KingPaswel.Controls;

public class AreaSparklineControl : FrameworkElement
{
    public static readonly DependencyProperty AccentColorProperty =
        DependencyProperty.Register(nameof(AccentColor), typeof(Color), typeof(AreaSparklineControl),
            new FrameworkPropertyMetadata(Color.FromRgb(255, 159, 26), FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty UseThemeAccentProperty =
        DependencyProperty.Register(nameof(UseThemeAccent), typeof(bool), typeof(AreaSparklineControl),
            new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsRender));

    public Color AccentColor
    {
        get => (Color)GetValue(AccentColorProperty);
        set => SetValue(AccentColorProperty, value);
    }

    public bool UseThemeAccent
    {
        get => (bool)GetValue(UseThemeAccentProperty);
        set => SetValue(UseThemeAccentProperty, value);
    }

    public IReadOnlyList<double> Values { get; private set; } = Array.Empty<double>();
    public double FixedMax { get; set; } = 100.0;

    public void UpdateValues(IReadOnlyList<double> vals, double fixedMax = 100.0)
    {
        Values = vals;
        FixedMax = fixedMax;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w < 10 || h < 14) return;

        // Subtle horizontal gridlines
        var gridPen = new Pen(new SolidColorBrush(Color.FromArgb(40, 120, 126, 150)), 1.0);
        for (int g = 1; g <= 3; g++)
        {
            double gy = h * (g / 4.0);
            dc.DrawLine(gridPen, new Point(0, gy), new Point(w, gy));
        }

        if (Values.Count < 2) return;
        double max = FixedMax > 0 ? FixedMax : Math.Max(20.0, Values.Max());
        double bottom = h - 2;

        var lineGeom = new StreamGeometry();
        var areaGeom = new StreamGeometry();
        Point lastPt = new Point(0, bottom);

        using (var lctx = lineGeom.Open())
        using (var actx = areaGeom.Open())
        {
            for (int i = 0; i < Values.Count; i++)
            {
                double x = (double)i / (Values.Count - 1) * w;
                double frac = Math.Clamp(Values[i] / max, 0, 1);
                double y = bottom - frac * (h - 8);
                var pt = new Point(x, y);
                if (i == 0)
                {
                    lctx.BeginFigure(pt, false, false);
                    actx.BeginFigure(new Point(x, bottom), true, true);
                    actx.LineTo(pt, false, false);
                }
                else
                {
                    lctx.LineTo(pt, true, true);
                    actx.LineTo(pt, false, false);
                }
                lastPt = pt;
            }
            actx.LineTo(new Point(lastPt.X, bottom), false, false);
        }
        lineGeom.Freeze();
        areaGeom.Freeze();

        var ac = UseThemeAccent
            ? KingPaswel.Services.AppSettingsService.CurrentTheme.Main
            : AccentColor;
        var fill = new LinearGradientBrush(
            Color.FromArgb(95, ac.R, ac.G, ac.B),
            Color.FromArgb(4, ac.R, ac.G, ac.B),
            new Point(0, 0), new Point(0, 1));
        dc.DrawGeometry(fill, null, areaGeom);
        dc.DrawGeometry(null, new Pen(new SolidColorBrush(Color.FromArgb(65, ac.R, ac.G, ac.B)), 4.0) { LineJoin = PenLineJoin.Round }, lineGeom);
        dc.DrawGeometry(null, new Pen(new SolidColorBrush(ac), 1.8) { LineJoin = PenLineJoin.Round }, lineGeom);

        // Live endpoint pulse dot
        dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(90, ac.R, ac.G, ac.B)), null, lastPt, 5.5, 5.5);
        dc.DrawEllipse(Brushes.White, new Pen(new SolidColorBrush(ac), 1.2), lastPt, 2.8, 2.8);
    }
}
