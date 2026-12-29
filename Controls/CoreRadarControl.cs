using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace KingPaswel.Controls;

public class CoreRadarControl : FrameworkElement
{
    public static readonly DependencyProperty TotalPercentProperty =
        DependencyProperty.Register(nameof(TotalPercent), typeof(int), typeof(CoreRadarControl),
            new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty CpuPercentProperty =
        DependencyProperty.Register(nameof(CpuPercent), typeof(int), typeof(CoreRadarControl),
            new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty CpuSubTextProperty =
        DependencyProperty.Register(nameof(CpuSubText), typeof(string), typeof(CoreRadarControl),
            new FrameworkPropertyMetadata("4 threads | 2.5 GHz", FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty RamPercentProperty =
        DependencyProperty.Register(nameof(RamPercent), typeof(int), typeof(CoreRadarControl),
            new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty RamSubTextProperty =
        DependencyProperty.Register(nameof(RamSubText), typeof(string), typeof(CoreRadarControl),
            new FrameworkPropertyMetadata("0 / 0 GB", FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty GpuPercentProperty =
        DependencyProperty.Register(nameof(GpuPercent), typeof(int), typeof(CoreRadarControl),
            new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty GpuSubTextProperty =
        DependencyProperty.Register(nameof(GpuSubText), typeof(string), typeof(CoreRadarControl),
            new FrameworkPropertyMetadata("0 / 0 GB", FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty DiskPercentProperty =
        DependencyProperty.Register(nameof(DiskPercent), typeof(int), typeof(CoreRadarControl),
            new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty DiskSubTextProperty =
        DependencyProperty.Register(nameof(DiskSubText), typeof(string), typeof(CoreRadarControl),
            new FrameworkPropertyMetadata("C: 0 GB free", FrameworkPropertyMetadataOptions.AffectsRender));

    public int TotalPercent { get => (int)GetValue(TotalPercentProperty); set => SetValue(TotalPercentProperty, value); }
    public int CpuPercent { get => (int)GetValue(CpuPercentProperty); set => SetValue(CpuPercentProperty, value); }
    public string CpuSubText { get => (string)GetValue(CpuSubTextProperty); set => SetValue(CpuSubTextProperty, value); }
    public int RamPercent { get => (int)GetValue(RamPercentProperty); set => SetValue(RamPercentProperty, value); }
    public string RamSubText { get => (string)GetValue(RamSubTextProperty); set => SetValue(RamSubTextProperty, value); }
    public int GpuPercent { get => (int)GetValue(GpuPercentProperty); set => SetValue(GpuPercentProperty, value); }
    public string GpuSubText { get => (string)GetValue(GpuSubTextProperty); set => SetValue(GpuSubTextProperty, value); }
    public int DiskPercent { get => (int)GetValue(DiskPercentProperty); set => SetValue(DiskPercentProperty, value); }
    public string DiskSubText { get => (string)GetValue(DiskSubTextProperty); set => SetValue(DiskSubTextProperty, value); }

    private static FontFamily DisplayFf => Application.Current?.Resources["DisplayFont"] as FontFamily
        ?? new(new Uri("pack://application:,,,/KingPaswel;component/"), "Assets/Fonts/#Prompt");
    private static FontFamily UiFf => Application.Current?.Resources["UiFont"] as FontFamily
        ?? new(new Uri("pack://application:,,,/KingPaswel;component/"), "Assets/Fonts/#Prompt");
    private static readonly FontFamily MonoFf = new(new Uri("pack://application:,,,/KingPaswel;component/"), "Assets/Fonts/#JetBrains Mono");

    private static readonly Typeface UiBold = new(DisplayFf, FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
    private static readonly Typeface UiSemi = new(UiFf, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
    private static readonly Typeface MonoTf = new(MonoFf, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w < 60 || h < 60) return;

        double size = Math.Min(w, h);
        double cx = w / 2.0, cy = h / 2.0;
        double outerR = size * 0.47;
        var center = new Point(cx, cy);
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;

        var th = KingPaswel.Services.AppSettingsService.CurrentTheme;
        // Ambient accent aura glow
        var aura = new RadialGradientBrush(
            Color.FromArgb(46, th.Main.R, th.Main.G, th.Main.B),
            Color.FromArgb(0, th.Main.R, th.Main.G, th.Main.B));
        dc.DrawEllipse(aura, null, center, outerR * 1.12, outerR * 1.12);

        // Outer dark carbon chassis disc
        var bezelBrush = new LinearGradientBrush(
            Color.FromRgb(64, 68, 84),
            Color.FromRgb(26, 27, 36),
            new Point(0, 0), new Point(1, 1));
        dc.DrawEllipse(new RadialGradientBrush(Color.FromRgb(22, 24, 32), Color.FromRgb(10, 11, 15)),
            new Pen(bezelBrush, 1.8), center, outerR, outerR);

        // Segmented outer micro-ticks
        double rTickOut = outerR * 0.96;
        for (int i = 0; i < 72; i++)
        {
            double deg = i * 5.0 - 90.0;
            double rad = deg * Math.PI / 180.0;
            bool major = i % 6 == 0;
            double rIn = major ? outerR * 0.915 : outerR * 0.938;
            var col = major ? Color.FromArgb(180, th.Light.R, th.Light.G, th.Light.B) : Color.FromArgb(75, 130, 138, 160);
            dc.DrawLine(new Pen(new SolidColorBrush(col), major ? 1.6 : 0.9),
                new Point(cx + Math.Cos(rad) * rIn, cy + Math.Sin(rad) * rIn),
                new Point(cx + Math.Cos(rad) * rTickOut, cy + Math.Sin(rad) * rTickOut));
        }

        // Crosshair subtle dividers
        double secOuter = outerR * 0.89;
        double secInner = outerR * 0.56;
        var divPen = new Pen(new SolidColorBrush(Color.FromArgb(100, 72, 76, 94)), 1.0);
        foreach (double aDeg in new[] { 0, 90, 180, 270 })
        {
            double rad = aDeg * Math.PI / 180.0;
            dc.DrawLine(divPen,
                new Point(cx + Math.Cos(rad) * secInner, cy + Math.Sin(rad) * secInner),
                new Point(cx + Math.Cos(rad) * secOuter, cy + Math.Sin(rad) * secOuter));
        }

        // 4 Color-Coded Royal Quadrant Arcs
        DrawQuadrant(dc, center, outerR, size, dpi, -82, -8, RamPercent, "MEMORY", RamSubText,
            Color.FromRgb(241, 245, 249), Color.FromRgb(203, 213, 225), false);
        DrawQuadrant(dc, center, outerR, size, dpi, 8, 82, DiskPercent, "STORAGE", DiskSubText,
            th.Main, th.Dark, true);
        DrawQuadrant(dc, center, outerR, size, dpi, 98, 172, GpuPercent, "GPU", GpuSubText,
            Color.FromRgb(203, 213, 225), Color.FromRgb(148, 163, 184), true);
        DrawQuadrant(dc, center, outerR, size, dpi, 188, 262, CpuPercent, "CPU", CpuSubText,
            th.Light, th.Dark, false);

        // Inner precision glass ring
        double midR = outerR * 0.545;
        dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(12, 13, 18)),
            new Pen(new SolidColorBrush(Color.FromArgb(140, th.Main.R, th.Main.G, th.Main.B)), 1.2), center, midR, midR);

        // Kinetic accent dotted equalizer ring
        int dots = 48;
        double dotR = outerR * 0.482;
        int lit = (int)Math.Round((Math.Clamp(TotalPercent, 0, 100) / 100.0) * dots);
        for (int i = 0; i < dots; i++)
        {
            double rad = (i * (360.0 / dots) - 90.0) * Math.PI / 180.0;
            bool isLit = i < lit;
            var pt = new Point(cx + Math.Cos(rad) * dotR, cy + Math.Sin(rad) * dotR);
            if (isLit)
            {
                dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(75, th.Main.R, th.Main.G, th.Main.B)), null, pt, size * 0.011, size * 0.011);
                dc.DrawEllipse(new SolidColorBrush(th.Light), null, pt, size * 0.0062, size * 0.0062);
            }
            else
            {
                dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(75, 110, 116, 138)), null, pt, size * 0.0044, size * 0.0044);
            }
        }

        // Center dark obsidian core
        dc.DrawEllipse(new RadialGradientBrush(Color.FromRgb(22, 23, 30), Color.FromRgb(8, 9, 12)),
            new Pen(new SolidColorBrush(Color.FromArgb(80, 75, 80, 100)), 1.0), center, outerR * 0.42, outerR * 0.42);

        // Center percentage readout
        var pctFt = new FormattedText($"{TotalPercent}%", CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            UiBold, Math.Max(26, size * 0.145), Brushes.White, dpi);
        dc.DrawText(pctFt, new Point(cx - pctFt.Width / 2.0, cy - pctFt.Height * 0.66));

        // Amber badge pill under percentage: SYSTEM LOAD
        var pillW = size * 0.28;
        var pillH = size * 0.056;
        var pillRect = new Rect(cx - pillW / 2.0, cy + size * 0.058, pillW, pillH);
        dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(40, th.Main.R, th.Main.G, th.Main.B)),
            new Pen(new SolidColorBrush(Color.FromArgb(145, th.Main.R, th.Main.G, th.Main.B)), 1.0),
            pillRect, pillH / 2.0, pillH / 2.0);

        var loadFt = new FormattedText("SYSTEM LOAD", CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            MonoTf, Math.Max(8, size * 0.022), new SolidColorBrush(th.Light), dpi);
        dc.DrawText(loadFt, new Point(cx - loadFt.Width / 2.0, pillRect.Y + (pillH - loadFt.Height) / 2.0));
    }

    private static void DrawQuadrant(DrawingContext dc, Point center, double outerR, double size, double dpi,
        double startDeg, double endDeg, int pct, string label, string subText,
        Color cStart, Color cEnd, bool bottomHalf)
    {
        double arcR = outerR * 0.725;
        double sweep = endDeg - startDeg;
        double frac = Math.Clamp(pct, 0, 100) / 100.0;

        // Track arc
        DrawArc(dc, center, arcR, startDeg, endDeg,
            new Pen(new SolidColorBrush(Color.FromArgb(95, 54, 58, 74)), size * 0.017)
            { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round });

        // Active colored arc
        if (frac > 0.01)
        {
            double activeEnd = startDeg + frac * sweep;
            var grad = new LinearGradientBrush(cStart, cEnd, new Point(0, 0), new Point(1, 1));
            DrawArc(dc, center, arcR, startDeg, activeEnd,
                new Pen(new SolidColorBrush(Color.FromArgb(65, cStart.R, cStart.G, cStart.B)), size * 0.032)
                { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round });
            DrawArc(dc, center, arcR, startDeg, activeEnd,
                new Pen(grad, size * 0.017)
                { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round });
        }

        // Glowing endpoint knob
        double dotDeg = startDeg + frac * sweep;
        double dotRad = dotDeg * Math.PI / 180.0;
        var dotPt = new Point(center.X + Math.Cos(dotRad) * arcR, center.Y + Math.Sin(dotRad) * arcR);
        dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(90, cStart.R, cStart.G, cStart.B)), null, dotPt, size * 0.022, size * 0.022);
        dc.DrawEllipse(Brushes.White, new Pen(new SolidColorBrush(cEnd), 1.4), dotPt, size * 0.0095, size * 0.0095);

        // Label + percentage
        double midDeg = (startDeg + endDeg) / 2.0;
        double midRad = midDeg * Math.PI / 180.0;
        double rot = bottomHalf ? midDeg - 90.0 : midDeg + 90.0;

        double lblR = outerR * 0.835;
        var lp = new Point(center.X + Math.Cos(midRad) * lblR, center.Y + Math.Sin(midRad) * lblR);
        var ftLbl = new FormattedText($"{label}  {pct}%", CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            UiSemi, Math.Max(8, size * 0.024), new SolidColorBrush(cStart), dpi);
        dc.PushTransform(new RotateTransform(rot, lp.X, lp.Y));
        dc.DrawText(ftLbl, new Point(lp.X - ftLbl.Width / 2.0, lp.Y - ftLbl.Height / 2.0));
        dc.Pop();

        double subR = outerR * 0.635;
        var sp = new Point(center.X + Math.Cos(midRad) * subR, center.Y + Math.Sin(midRad) * subR);
        var ftSub = new FormattedText(subText, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            MonoTf, Math.Max(7, size * 0.019), new SolidColorBrush(Color.FromRgb(166, 173, 192)), dpi);
        dc.PushTransform(new RotateTransform(rot, sp.X, sp.Y));
        dc.DrawText(ftSub, new Point(sp.X - ftSub.Width / 2.0, sp.Y - ftSub.Height / 2.0));
        dc.Pop();
    }

    private static void DrawArc(DrawingContext dc, Point center, double r, double startDeg, double endDeg, Pen pen)
    {
        if (Math.Abs(endDeg - startDeg) < 0.2) return;
        double sRad = startDeg * Math.PI / 180.0;
        double eRad = endDeg * Math.PI / 180.0;
        var start = new Point(center.X + Math.Cos(sRad) * r, center.Y + Math.Sin(sRad) * r);
        var end = new Point(center.X + Math.Cos(eRad) * r, center.Y + Math.Sin(eRad) * r);
        bool large = Math.Abs(endDeg - startDeg) > 180.0;
        var geom = new StreamGeometry();
        using (var ctx = geom.Open())
        {
            ctx.BeginFigure(start, false, false);
            ctx.ArcTo(end, new Size(r, r), 0, large, SweepDirection.Clockwise, true, false);
        }
        geom.Freeze();
        dc.DrawGeometry(null, pen, geom);
    }
}
