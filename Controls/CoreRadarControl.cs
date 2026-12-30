using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace KingPaswel.Controls;

public class CoreRadarControl : FrameworkElement
{
    public static readonly DependencyProperty TotalPercentProperty =
        DependencyProperty.Register(nameof(TotalPercent), typeof(int), typeof(CoreRadarControl),
            new FrameworkPropertyMetadata(0, OnValueChanged));

    public static readonly DependencyProperty CpuPercentProperty =
        DependencyProperty.Register(nameof(CpuPercent), typeof(int), typeof(CoreRadarControl),
            new FrameworkPropertyMetadata(0, OnValueChanged));

    public static readonly DependencyProperty CpuSubTextProperty =
        DependencyProperty.Register(nameof(CpuSubText), typeof(string), typeof(CoreRadarControl),
            new FrameworkPropertyMetadata("4 threads | 2.5 GHz", FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty RamPercentProperty =
        DependencyProperty.Register(nameof(RamPercent), typeof(int), typeof(CoreRadarControl),
            new FrameworkPropertyMetadata(0, OnValueChanged));

    public static readonly DependencyProperty RamSubTextProperty =
        DependencyProperty.Register(nameof(RamSubText), typeof(string), typeof(CoreRadarControl),
            new FrameworkPropertyMetadata("0 / 0 GB", FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty GpuPercentProperty =
        DependencyProperty.Register(nameof(GpuPercent), typeof(int), typeof(CoreRadarControl),
            new FrameworkPropertyMetadata(0, OnValueChanged));

    public static readonly DependencyProperty GpuSubTextProperty =
        DependencyProperty.Register(nameof(GpuSubText), typeof(string), typeof(CoreRadarControl),
            new FrameworkPropertyMetadata("0 / 0 GB", FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty GpuTempCProperty =
        DependencyProperty.Register(nameof(GpuTempC), typeof(int?), typeof(CoreRadarControl),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty CpuTempCProperty =
        DependencyProperty.Register(nameof(CpuTempC), typeof(int?), typeof(CoreRadarControl),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public static readonly DependencyProperty DiskPercentProperty =
        DependencyProperty.Register(nameof(DiskPercent), typeof(int), typeof(CoreRadarControl),
            new FrameworkPropertyMetadata(0, OnValueChanged));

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
    public int? GpuTempC { get => (int?)GetValue(GpuTempCProperty); set => SetValue(GpuTempCProperty, value); }
    public int? CpuTempC { get => (int?)GetValue(CpuTempCProperty); set => SetValue(CpuTempCProperty, value); }
    public int DiskPercent { get => (int)GetValue(DiskPercentProperty); set => SetValue(DiskPercentProperty, value); }
    public string DiskSubText { get => (string)GetValue(DiskSubTextProperty); set => SetValue(DiskSubTextProperty, value); }

    private static FontFamily DisplayFf => Application.Current?.Resources["DisplayFont"] as FontFamily
        ?? new(new Uri("pack://application:,,,/KingPaswel;component/"), "Assets/Fonts/#Prompt");
    private static FontFamily UiFf => Application.Current?.Resources["UiFont"] as FontFamily
        ?? new(new Uri("pack://application:,,,/KingPaswel;component/"), "Assets/Fonts/#Prompt");
    private static readonly FontFamily MonoFf = new(new Uri("pack://application:,,,/KingPaswel;component/"), "Assets/Fonts/#JetBrains Mono");

    private static Typeface? _cachedUiBold;
    private static Typeface? _cachedUiSemi;
    private static FontFamily? _cachedDispFf;
    private static FontFamily? _cachedUiFf;
    private static readonly Typeface MonoTf = new(MonoFf, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

    // Cached static frozen brushes/pens to eliminate per-frame GC allocations
    private static readonly Pen ChassisBezelPen = CreateFrozenLinearPen(Color.FromRgb(64, 68, 84), Color.FromRgb(26, 27, 36), 1.8);
    private static readonly Brush ChassisFillBrush = CreateFrozenRadialBrush(Color.FromRgb(22, 24, 32), Color.FromRgb(10, 11, 15));
    private static readonly Brush CoreFillBrush = CreateFrozenRadialBrush(Color.FromRgb(22, 23, 30), Color.FromRgb(8, 9, 12));
    private static readonly Brush InnerRingBgBrush = CreateFrozenSolid(Color.FromRgb(12, 13, 18));
    private static readonly Brush UnlitDotBrush = CreateFrozenSolid(Color.FromArgb(75, 110, 116, 138));
    private static readonly Brush SubTextBrush = CreateFrozenSolid(Color.FromRgb(166, 173, 192));
    private static readonly Brush FocusSubBrush = CreateFrozenSolid(Color.FromRgb(203, 213, 225));
    private static readonly Brush NaTempBrush = CreateFrozenSolid(Color.FromRgb(138, 145, 166));
    private static readonly Brush SepBrush = CreateFrozenSolid(Color.FromRgb(108, 114, 136));
    private static readonly Pen DivPen = CreateFrozenPen(Color.FromArgb(100, 72, 76, 94), 1.0);
    private static readonly Pen MinorTickPen = CreateFrozenPen(Color.FromArgb(75, 130, 138, 160), 0.9);
    private static readonly double[] DivAnglesRad = { 0, Math.PI * 0.5, Math.PI, Math.PI * 1.5 };
    private static readonly double[] TickCos = Enumerable.Range(0, 72).Select(i => Math.Cos((i * 5.0 - 90.0) * Math.PI / 180.0)).ToArray();
    private static readonly double[] TickSin = Enumerable.Range(0, 72).Select(i => Math.Sin((i * 5.0 - 90.0) * Math.PI / 180.0)).ToArray();
    private static readonly double[] DotCos = Enumerable.Range(0, 48).Select(i => Math.Cos((i * (360.0 / 48.0) - 90.0) * Math.PI / 180.0)).ToArray();
    private static readonly double[] DotSin = Enumerable.Range(0, 48).Select(i => Math.Sin((i * (360.0 / 48.0) - 90.0) * Math.PI / 180.0)).ToArray();

    private static Typeface UiBold
    {
        get
        {
            var ff = DisplayFf;
            if (_cachedUiBold == null || !Equals(_cachedDispFf, ff))
            {
                _cachedDispFf = ff;
                _cachedUiBold = new Typeface(ff, FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
            }
            return _cachedUiBold;
        }
    }

    private static Typeface UiSemi
    {
        get
        {
            var ff = UiFf;
            if (_cachedUiSemi == null || !Equals(_cachedUiFf, ff))
            {
                _cachedUiFf = ff;
                _cachedUiSemi = new Typeface(ff, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
            }
            return _cachedUiSemi;
        }
    }

    private static SolidColorBrush CreateFrozenSolid(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    private static Pen CreateFrozenPen(Color c, double thickness)
    {
        var p = new Pen(CreateFrozenSolid(c), thickness);
        p.Freeze();
        return p;
    }

    private static Pen CreateFrozenLinearPen(Color c1, Color c2, double thickness)
    {
        var b = new LinearGradientBrush(c1, c2, new Point(0, 0), new Point(1, 1));
        b.Freeze();
        var p = new Pen(b, thickness);
        p.Freeze();
        return p;
    }

    private static RadialGradientBrush CreateFrozenRadialBrush(Color c1, Color c2)
    {
        var b = new RadialGradientBrush(c1, c2);
        b.Freeze();
        return b;
    }

    private Pen? _cachedMajorTickPen;
    private Color _cachedTickColor;
    private Pen GetMajorTickPen(Color light)
    {
        if (_cachedMajorTickPen == null || _cachedTickColor != light)
        {
            _cachedTickColor = light;
            _cachedMajorTickPen = CreateFrozenPen(Color.FromArgb(180, light.R, light.G, light.B), 1.6);
        }
        return _cachedMajorTickPen;
    }

    // Interactive hover state & smooth animation fields
    private string? _hoveredSector; // null | "cpu" | "memory" | "storage" | "gpu"
    private double _animPercent;
    private double _centerScale = 1.0;
    private double _centerFade = 1.0;
    private readonly double[] _sectorHover = new double[4]; // 0=memory, 1=storage, 2=gpu, 3=cpu
    private readonly DispatcherTimer _animTimer;
    private bool _hasInitializedAnim;

    public string? HoveredSector => _hoveredSector;

    public CoreRadarControl()
    {
        _animTimer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(20) };
        _animTimer.Tick += AnimTimer_Tick;
        MouseMove += CoreRadarControl_MouseMove;
        MouseLeave += CoreRadarControl_MouseLeave;
        IsVisibleChanged += (_, e) =>
        {
            if (e.NewValue is false) _animTimer.Stop();
        };
        Unloaded += (_, _) => _animTimer.Stop();
    }

    private static void OnValueChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is CoreRadarControl r)
        {
            if (!r._hasInitializedAnim)
            {
                r._animPercent = r.GetTargetPercent();
                r._hasInitializedAnim = true;
            }
            if (r.IsVisible)
            {
                r.StartAnim();
                r.InvalidateVisual();
            }
            else
            {
                r._animPercent = r.GetTargetPercent();
            }
        }
    }

    public void SetHoveredSectorForTest(string? sector, bool instant = true)
    {
        SetHoveredSector(sector);
        if (instant)
        {
            _animPercent = GetTargetPercent();
            _centerScale = 1.0;
            _centerFade = 1.0;
            string[] names = { "memory", "storage", "gpu", "cpu" };
            for (int i = 0; i < 4; i++)
                _sectorHover[i] = _hoveredSector == names[i] ? 1.0 : 0.0;
            _animTimer.Stop();
            InvalidateVisual();
        }
    }

    private void CoreRadarControl_MouseMove(object sender, MouseEventArgs e)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w < 60 || h < 60) return;

        var pos = e.GetPosition(this);
        double dx = pos.X - w / 2.0;
        double dy = pos.Y - h / 2.0;
        double dist = Math.Sqrt(dx * dx + dy * dy);
        double outerR = Math.Min(w, h) * 0.47;

        string? hit = null;
        if (dist >= outerR * 0.45 && dist <= outerR * 1.02)
        {
            double deg = Math.Atan2(dy, dx) * 180.0 / Math.PI;
            if (deg >= -180 && deg < -90) hit = "cpu";
            else if (deg >= -90 && deg < 0) hit = "memory";
            else if (deg >= 0 && deg < 90) hit = "storage";
            else hit = "gpu";
        }

        SetHoveredSector(hit);
    }

    private void CoreRadarControl_MouseLeave(object sender, MouseEventArgs e) => SetHoveredSector(null);

    private void SetHoveredSector(string? sector)
    {
        if (_hoveredSector == sector) return;
        _hoveredSector = sector;
        Cursor = sector != null ? Cursors.Hand : Cursors.Arrow;
        // Subtle pop & fade-in trigger when switching center focus
        _centerScale = 0.89;
        _centerFade = 0.42;
        StartAnim();
    }

    private int GetTargetPercent() => _hoveredSector switch
    {
        "cpu" => CpuPercent,
        "memory" => RamPercent,
        "storage" => DiskPercent,
        "gpu" => GpuPercent,
        _ => TotalPercent
    };

    private void StartAnim()
    {
        if (IsVisible && !_animTimer.IsEnabled)
            _animTimer.Start();
    }

    private void AnimTimer_Tick(object? sender, EventArgs e)
    {
        bool moving = false;

        double targetPct = GetTargetPercent();
        double dPct = targetPct - _animPercent;
        if (Math.Abs(dPct) > 0.15)
        {
            _animPercent += dPct * 0.24;
            moving = true;
        }
        else
        {
            _animPercent = targetPct;
        }

        double dScale = 1.0 - _centerScale;
        if (Math.Abs(dScale) > 0.004)
        {
            _centerScale += dScale * 0.26;
            moving = true;
        }
        else
        {
            _centerScale = 1.0;
        }

        double dFade = 1.0 - _centerFade;
        if (Math.Abs(dFade) > 0.01)
        {
            _centerFade += dFade * 0.26;
            moving = true;
        }
        else
        {
            _centerFade = 1.0;
        }

        string[] names = { "memory", "storage", "gpu", "cpu" };
        for (int i = 0; i < 4; i++)
        {
            double targetH = _hoveredSector == names[i] ? 1.0 : 0.0;
            double dH = targetH - _sectorHover[i];
            if (Math.Abs(dH) > 0.01)
            {
                _sectorHover[i] += dH * 0.25;
                moving = true;
            }
            else
            {
                _sectorHover[i] = targetH;
            }
        }

        InvalidateVisual();
        if (!moving) _animTimer.Stop();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w < 60 || h < 60) return;

        // Ensure hit-testing catches mouse movement everywhere across the radar area
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));

        double size = Math.Min(w, h);
        double cx = w / 2.0, cy = h / 2.0;
        double outerR = size * 0.47;
        var center = new Point(cx, cy);
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;

        var th = KingPaswel.Services.AppSettingsService.CurrentTheme;
        var (focusLabel, focusSub, focusAccent, focusLight) = GetFocusMeta(th);

        // Ambient accent aura glow (subtle shift toward hovered quadrant color)
        var aura = new RadialGradientBrush(
            Color.FromArgb(_hoveredSector != null ? (byte)64 : (byte)46, focusAccent.R, focusAccent.G, focusAccent.B),
            Color.FromArgb(0, focusAccent.R, focusAccent.G, focusAccent.B));
        dc.DrawEllipse(aura, null, center, outerR * 1.12, outerR * 1.12);

        // Outer dark carbon chassis disc
        dc.DrawEllipse(ChassisFillBrush, ChassisBezelPen, center, outerR, outerR);

        // Soft hovered quadrant wedge highlight behind ticks/arcs
        DrawSectorWedgeHighlight(dc, center, outerR * 0.89, -90, 0, _sectorHover[0], Color.FromRgb(226, 232, 240));
        DrawSectorWedgeHighlight(dc, center, outerR * 0.89, 0, 90, _sectorHover[1], th.Main);
        DrawSectorWedgeHighlight(dc, center, outerR * 0.89, 90, 180, _sectorHover[2], Color.FromRgb(203, 213, 225));
        DrawSectorWedgeHighlight(dc, center, outerR * 0.89, 180, 270, _sectorHover[3], th.Light);

        // Segmented outer micro-ticks (using precomputed trig + frozen pens)
        double rTickOut = outerR * 0.96;
        double rMajorIn = outerR * 0.915;
        double rMinorIn = outerR * 0.938;
        var majorTickPen = GetMajorTickPen(th.Light);
        for (int i = 0; i < 72; i++)
        {
            bool major = i % 6 == 0;
            double rIn = major ? rMajorIn : rMinorIn;
            double cos = TickCos[i], sin = TickSin[i];
            dc.DrawLine(major ? majorTickPen : MinorTickPen,
                new Point(cx + cos * rIn, cy + sin * rIn),
                new Point(cx + cos * rTickOut, cy + sin * rTickOut));
        }

        // Crosshair subtle dividers
        double secOuter = outerR * 0.89;
        double secInner = outerR * 0.56;
        for (int i = 0; i < 4; i++)
        {
            double rad = DivAnglesRad[i];
            double cos = Math.Cos(rad), sin = Math.Sin(rad);
            dc.DrawLine(DivPen,
                new Point(cx + cos * secInner, cy + sin * secInner),
                new Point(cx + cos * secOuter, cy + sin * secOuter));
        }

        // Dim non-hovered quadrants gently when user hovers a specific quadrant
        double anyHover = Math.Max(Math.Max(_sectorHover[0], _sectorHover[1]), Math.Max(_sectorHover[2], _sectorHover[3]));

        // 4 Color-Coded Royal Quadrant Arcs
        DrawQuadrant(dc, center, outerR, size, dpi, -82, -8, RamPercent, "MEMORY", RamSubText,
            Color.FromRgb(241, 245, 249), Color.FromRgb(203, 213, 225), false, _sectorHover[0], anyHover);
        DrawQuadrant(dc, center, outerR, size, dpi, 8, 82, DiskPercent, "STORAGE", DiskSubText,
            th.Main, th.Dark, true, _sectorHover[1], anyHover);
        DrawQuadrant(dc, center, outerR, size, dpi, 98, 172, GpuPercent, "GPU", GpuSubText,
            Color.FromRgb(203, 213, 225), Color.FromRgb(148, 163, 184), true, _sectorHover[2], anyHover);
        DrawQuadrant(dc, center, outerR, size, dpi, 188, 262, CpuPercent, "CPU", CpuSubText,
            th.Light, th.Dark, false, _sectorHover[3], anyHover);

        // Inner precision glass ring (shifts glow color when hovering a quadrant)
        double midR = outerR * 0.545;
        byte ringAlpha = (byte)(140 + anyHover * 75);
        dc.DrawEllipse(InnerRingBgBrush,
            CreateFrozenPen(Color.FromArgb(ringAlpha, focusAccent.R, focusAccent.G, focusAccent.B), 1.2 + anyHover * 0.8),
            center, midR, midR);

        // Kinetic accent dotted equalizer ring (animates smoothly to hovered sector %)
        int displayPct = (int)Math.Clamp(Math.Round(_hasInitializedAnim ? _animPercent : TotalPercent), 0, 100);
        const int dots = 48;
        double dotR = outerR * 0.482;
        int lit = (int)Math.Round((displayPct / 100.0) * dots);
        var litGlowBrush = CreateFrozenSolid(Color.FromArgb(80, focusAccent.R, focusAccent.G, focusAccent.B));
        var litCoreBrush = CreateFrozenSolid(focusLight);
        double litGlowR = size * 0.0115;
        double litCoreR = size * 0.0064;
        double unlitR = size * 0.0044;
        for (int i = 0; i < dots; i++)
        {
            var pt = new Point(cx + DotCos[i] * dotR, cy + DotSin[i] * dotR);
            if (i < lit)
            {
                dc.DrawEllipse(litGlowBrush, null, pt, litGlowR, litGlowR);
                dc.DrawEllipse(litCoreBrush, null, pt, litCoreR, litCoreR);
            }
            else
            {
                dc.DrawEllipse(UnlitDotBrush, null, pt, unlitR, unlitR);
            }
        }

        // Center dark obsidian core
        dc.DrawEllipse(CoreFillBrush,
            CreateFrozenPen(Color.FromArgb((byte)(80 + anyHover * 55), focusAccent.R, focusAccent.G, focusAccent.B), 1.0),
            center, outerR * 0.42, outerR * 0.42);

        // Animated Center Readout (pop scale + gentle fade on hover switch)
        dc.PushOpacity(_centerFade);
        dc.PushTransform(new ScaleTransform(_centerScale, _centerScale, cx, cy));

        double pctYOffset = (_hoveredSector != null || GpuTempC.HasValue || CpuTempC.HasValue) ? 0.74 : 0.66;
        var pctFt = new FormattedText($"{displayPct}%", CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            UiBold, Math.Max(26, size * 0.145), new SolidColorBrush(_hoveredSector != null ? focusLight : Colors.White), dpi);
        dc.DrawText(pctFt, new Point(cx - pctFt.Width / 2.0, cy - pctFt.Height * pctYOffset));

        // Focus badge pill under percentage
        var pillW = size * (_hoveredSector != null ? 0.30 : 0.28);
        var pillH = size * 0.056;
        var pillRect = new Rect(cx - pillW / 2.0, cy + size * 0.042, pillW, pillH);
        dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb((byte)(40 + anyHover * 25), focusAccent.R, focusAccent.G, focusAccent.B)),
            new Pen(new SolidColorBrush(Color.FromArgb((byte)(145 + anyHover * 65), focusAccent.R, focusAccent.G, focusAccent.B)), 1.0),
            pillRect, pillH / 2.0, pillH / 2.0);

        var loadFt = new FormattedText(focusLabel, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            MonoTf, Math.Max(8, size * 0.022), new SolidColorBrush(focusLight), dpi);
        dc.DrawText(loadFt, new Point(cx - loadFt.Width / 2.0, pillRect.Y + (pillH - loadFt.Height) / 2.0));

        // Bottom line inside center core: CPU & GPU temperatures (default / hover)
        if (_hoveredSector == null && (CpuTempC.HasValue || GpuTempC.HasValue))
        {
            if (CpuTempC.HasValue && GpuTempC.HasValue)
            {
                DrawCenterDualTempBadge(dc, cx, pillRect.Bottom + size * 0.017, size, dpi, CpuTempC.Value, GpuTempC.Value);
            }
            else if (CpuTempC.HasValue)
            {
                DrawCenterTempBadge(dc, cx, pillRect.Bottom + size * 0.017, size, dpi, CpuTempC.Value, $"CPU {CpuTempC.Value}°C");
            }
            else if (GpuTempC.HasValue)
            {
                DrawCenterTempBadge(dc, cx, pillRect.Bottom + size * 0.017, size, dpi, GpuTempC.Value, $"GPU {GpuTempC.Value}°C");
            }
        }
        else if (_hoveredSector == "cpu")
        {
            var subFt = new FormattedText(focusSub, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                MonoTf, Math.Max(7.5, size * 0.019), FocusSubBrush, dpi);
            dc.DrawText(subFt, new Point(cx - subFt.Width / 2.0, pillRect.Bottom + size * 0.012));
            if (CpuTempC.HasValue)
            {
                DrawCenterTempBadge(dc, cx, pillRect.Bottom + size * 0.047, size, dpi, CpuTempC.Value, $"CPU {CpuTempC.Value}°C");
            }
            else
            {
                var naFt = new FormattedText("CPU TEMP N/A (BIOS)", CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                    MonoTf, Math.Max(6.5, size * 0.0155), NaTempBrush, dpi);
                dc.DrawText(naFt, new Point(cx - naFt.Width / 2.0, pillRect.Bottom + size * 0.048));
            }
        }
        else if (_hoveredSector == "gpu" && GpuTempC.HasValue)
        {
            var subFt = new FormattedText(focusSub, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                MonoTf, Math.Max(7.5, size * 0.019), FocusSubBrush, dpi);
            dc.DrawText(subFt, new Point(cx - subFt.Width / 2.0, pillRect.Bottom + size * 0.012));
            DrawCenterTempBadge(dc, cx, pillRect.Bottom + size * 0.047, size, dpi, GpuTempC.Value, $"GPU {GpuTempC.Value}°C");
        }
        else if (!string.IsNullOrEmpty(focusSub))
        {
            var subFt = new FormattedText(focusSub, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                MonoTf, Math.Max(7.5, size * 0.020), FocusSubBrush, dpi);
            dc.DrawText(subFt, new Point(cx - subFt.Width / 2.0, pillRect.Bottom + size * 0.016));
        }

        dc.Pop();
        dc.Pop();
    }

    private static Color TempColor(int tempC) =>
        tempC >= 90 ? Color.FromRgb(248, 113, 113)
      : tempC >= 80 ? Color.FromRgb(251, 146, 60)
      : tempC >= 68 ? Color.FromRgb(250, 204, 21)
      : Color.FromRgb(74, 222, 128);

    private static void DrawCenterDualTempBadge(DrawingContext dc, double cx, double y, double size, double dpi, int cpuC, int gpuC)
    {
        Color cc = TempColor(cpuC);
        Color gc = TempColor(gpuC);
        double fontSize = Math.Max(7.5, size * 0.0195);
        var ftCpu = new FormattedText($"CPU {cpuC}°C", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, MonoTf, fontSize, CreateFrozenSolid(cc), dpi);
        var ftSep = new FormattedText("·", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, MonoTf, fontSize, SepBrush, dpi);
        var ftGpu = new FormattedText($"GPU {gpuC}°C", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, MonoTf, fontSize, CreateFrozenSolid(gc), dpi);

        double dotSize = size * 0.010;
        double dGap = size * 0.008;
        double sGap = size * 0.013;
        double totalW = dotSize + dGap + ftCpu.Width + sGap + ftSep.Width + sGap + dotSize + dGap + ftGpu.Width;
        double x = cx - totalW / 2.0;

        var d1 = new Point(x + dotSize / 2.0, y + ftCpu.Height / 2.0);
        dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(75, cc.R, cc.G, cc.B)), null, d1, dotSize * 0.9, dotSize * 0.9);
        dc.DrawEllipse(new SolidColorBrush(cc), null, d1, dotSize * 0.45, dotSize * 0.45);
        x += dotSize + dGap;
        dc.DrawText(ftCpu, new Point(x, y));
        x += ftCpu.Width + sGap;
        dc.DrawText(ftSep, new Point(x, y));
        x += ftSep.Width + sGap;

        var d2 = new Point(x + dotSize / 2.0, y + ftGpu.Height / 2.0);
        dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(75, gc.R, gc.G, gc.B)), null, d2, dotSize * 0.9, dotSize * 0.9);
        dc.DrawEllipse(new SolidColorBrush(gc), null, d2, dotSize * 0.45, dotSize * 0.45);
        x += dotSize + dGap;
        dc.DrawText(ftGpu, new Point(x, y));
    }

    private static void DrawCenterTempBadge(DrawingContext dc, double cx, double y, double size, double dpi, int tempC, string text)
    {
        Color tc = TempColor(tempC);

        var ft = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            MonoTf, Math.Max(8, size * 0.021), new SolidColorBrush(tc), dpi);
        double dotSize = size * 0.012;
        double gap = size * 0.012;
        double totalW = dotSize + gap + ft.Width;
        double startX = cx - totalW / 2.0;

        // Subtle glowing indicator dot + crisp degree text
        var dotPt = new Point(startX + dotSize / 2.0, y + ft.Height / 2.0);
        dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(80, tc.R, tc.G, tc.B)), null, dotPt, dotSize * 0.95, dotSize * 0.95);
        dc.DrawEllipse(new SolidColorBrush(tc), null, dotPt, dotSize * 0.45, dotSize * 0.45);
        dc.DrawText(ft, new Point(startX + dotSize + gap, y));
    }

    private (string label, string sub, Color accent, Color light) GetFocusMeta(KingPaswel.Services.AccentTheme th) =>
        _hoveredSector switch
        {
            "cpu" => ("CPU LOAD", CpuSubText, th.Main, th.Light),
            "memory" => ("MEMORY USED", RamSubText, Color.FromRgb(203, 213, 225), Color.FromRgb(248, 250, 252)),
            "storage" => ("STORAGE USED", DiskSubText, th.Main, th.Light),
            "gpu" => ("GPU LOAD", GpuSubText, Color.FromRgb(148, 163, 184), Color.FromRgb(226, 232, 240)),
            _ => ("SYSTEM LOAD", "", th.Main, th.Light)
        };

    private static void DrawSectorWedgeHighlight(DrawingContext dc, Point center, double r,
        double startDeg, double endDeg, double weight, Color tint)
    {
        if (weight <= 0.01) return;
        double sRad = startDeg * Math.PI / 180.0;
        double eRad = endDeg * Math.PI / 180.0;
        var p1 = new Point(center.X + Math.Cos(sRad) * r, center.Y + Math.Sin(sRad) * r);
        var p2 = new Point(center.X + Math.Cos(eRad) * r, center.Y + Math.Sin(eRad) * r);
        var geom = new StreamGeometry();
        using (var ctx = geom.Open())
        {
            ctx.BeginFigure(center, true, true);
            ctx.LineTo(p1, false, false);
            ctx.ArcTo(p2, new Size(r, r), 0, false, SweepDirection.Clockwise, false, false);
        }
        geom.Freeze();

        var brush = new RadialGradientBrush(
            Color.FromArgb((byte)(weight * 34), tint.R, tint.G, tint.B),
            Color.FromArgb(0, tint.R, tint.G, tint.B));
        dc.DrawGeometry(brush, null, geom);
    }

    private static void DrawQuadrant(DrawingContext dc, Point center, double outerR, double size, double dpi,
        double startDeg, double endDeg, int pct, string label, string subText,
        Color cStart, Color cEnd, bool bottomHalf, double hoverWeight, double anyHover)
    {
        double opacity = 1.0 - Math.Max(0, anyHover - hoverWeight) * 0.42;
        dc.PushOpacity(opacity);

        double arcR = outerR * 0.725;
        double sweep = endDeg - startDeg;
        double frac = Math.Clamp(pct, 0, 100) / 100.0;
        double thickness = size * (0.017 + hoverWeight * 0.005);

        // Track arc
        DrawArc(dc, center, arcR, startDeg, endDeg,
            new Pen(new SolidColorBrush(Color.FromArgb((byte)(95 + hoverWeight * 35), 54, 58, 74)), thickness)
            { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round });

        // Active colored arc
        if (frac > 0.01)
        {
            double activeEnd = startDeg + frac * sweep;
            var grad = new LinearGradientBrush(cStart, cEnd, new Point(0, 0), new Point(1, 1));
            DrawArc(dc, center, arcR, startDeg, activeEnd,
                new Pen(new SolidColorBrush(Color.FromArgb((byte)(65 + hoverWeight * 65), cStart.R, cStart.G, cStart.B)), size * (0.032 + hoverWeight * 0.016))
                { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round });
            DrawArc(dc, center, arcR, startDeg, activeEnd,
                new Pen(grad, thickness)
                { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round });
        }

        // Glowing endpoint knob (slightly larger on hover)
        double dotDeg = startDeg + frac * sweep;
        double dotRad = dotDeg * Math.PI / 180.0;
        var dotPt = new Point(center.X + Math.Cos(dotRad) * arcR, center.Y + Math.Sin(dotRad) * arcR);
        dc.DrawEllipse(new SolidColorBrush(Color.FromArgb((byte)(90 + hoverWeight * 75), cStart.R, cStart.G, cStart.B)), null,
            dotPt, size * (0.022 + hoverWeight * 0.008), size * (0.022 + hoverWeight * 0.008));
        dc.DrawEllipse(Brushes.White, new Pen(new SolidColorBrush(cEnd), 1.4),
            dotPt, size * (0.0095 + hoverWeight * 0.0025), size * (0.0095 + hoverWeight * 0.0025));

        // Label + percentage
        double midDeg = (startDeg + endDeg) / 2.0;
        double midRad = midDeg * Math.PI / 180.0;
        double rot = bottomHalf ? midDeg - 90.0 : midDeg + 90.0;

        double lblR = outerR * 0.835;
        var lp = new Point(center.X + Math.Cos(midRad) * lblR, center.Y + Math.Sin(midRad) * lblR);
        var ftLbl = new FormattedText($"{label}  {pct}%", CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            UiSemi, Math.Max(8, size * (0.024 + hoverWeight * 0.003)), new SolidColorBrush(cStart), dpi);
        dc.PushTransform(new RotateTransform(rot, lp.X, lp.Y));
        dc.DrawText(ftLbl, new Point(lp.X - ftLbl.Width / 2.0, lp.Y - ftLbl.Height / 2.0));
        dc.Pop();

        double subR = outerR * 0.635;
        var sp = new Point(center.X + Math.Cos(midRad) * subR, center.Y + Math.Sin(midRad) * subR);
        var ftSub = new FormattedText(subText, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            MonoTf, Math.Max(7, size * 0.019), SubTextBrush, dpi);
        dc.PushTransform(new RotateTransform(rot, sp.X, sp.Y));
        dc.DrawText(ftSub, new Point(sp.X - ftSub.Width / 2.0, sp.Y - ftSub.Height / 2.0));
        dc.Pop();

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
