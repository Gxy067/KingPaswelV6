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

    private static readonly Pen GridPen = CreateFrozenPen(Color.FromArgb(40, 120, 126, 150), 1.0);
    private Color _cachedAccent;
    private LinearGradientBrush? _cachedFill;
    private Pen? _cachedGlowPen;
    private Pen? _cachedLinePen;
    private Brush? _cachedDotGlow;
    private Pen? _cachedDotPen;

    private static Pen CreateFrozenPen(Color c, double thickness, bool roundJoin = false)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        var p = new Pen(b, thickness);
        if (roundJoin) p.LineJoin = PenLineJoin.Round;
        p.Freeze();
        return p;
    }

    private void EnsureBrushes(Color ac)
    {
        if (_cachedFill != null && _cachedAccent == ac) return;
        _cachedAccent = ac;

        var fill = new LinearGradientBrush(
            Color.FromArgb(95, ac.R, ac.G, ac.B),
            Color.FromArgb(4, ac.R, ac.G, ac.B),
            new Point(0, 0), new Point(0, 1));
        fill.Freeze();
        _cachedFill = fill;

        _cachedGlowPen = CreateFrozenPen(Color.FromArgb(65, ac.R, ac.G, ac.B), 4.0, roundJoin: true);
        _cachedLinePen = CreateFrozenPen(ac, 1.8, roundJoin: true);

        var dotGlow = new SolidColorBrush(Color.FromArgb(90, ac.R, ac.G, ac.B));
        dotGlow.Freeze();
        _cachedDotGlow = dotGlow;

        _cachedDotPen = CreateFrozenPen(ac, 1.2);
    }

    public IReadOnlyList<double> Values { get; private set; } = Array.Empty<double>();
    public double FixedMax { get; set; } = 100.0;

    public void UpdateValues(IReadOnlyList<double> vals, double fixedMax = 100.0)
    {
        Values = vals;
        FixedMax = fixedMax;
        if (IsVisible)
            InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w < 10 || h < 14) return;

        // Subtle horizontal gridlines
        for (int g = 1; g <= 3; g++)
        {
            double gy = h * (g / 4.0);
            dc.DrawLine(GridPen, new Point(0, gy), new Point(w, gy));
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
        EnsureBrushes(ac);

        dc.DrawGeometry(_cachedFill, null, areaGeom);
        dc.DrawGeometry(null, _cachedGlowPen, lineGeom);
        dc.DrawGeometry(null, _cachedLinePen, lineGeom);

        // Live endpoint pulse dot
        dc.DrawEllipse(_cachedDotGlow, null, lastPt, 5.5, 5.5);
        dc.DrawEllipse(Brushes.White, _cachedDotPen, lastPt, 2.8, 2.8);
    }
}
