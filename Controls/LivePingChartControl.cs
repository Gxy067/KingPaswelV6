using System.Globalization;
using System.Windows;
using System.Windows.Media;
using KingPaswel.Services;

namespace KingPaswel.Controls;

public record PingSample(DateTime Time, double? TargetMs, double? RefMs, bool IsSpike);

/// <summary>
/// High-contrast live Ping, Jitter &amp; Packet Loss chart with Lag Spike dots
/// and optional reference comparison line (1.1.1.1) to distinguish ISP lag from game server lag.
/// </summary>
public class LivePingChartControl : FrameworkElement
{
    private readonly List<PingSample> _samples = new();
    private double _spikeThresholdMs = 80.0;
    private bool _showRefLine;

    public double SpikeThresholdMs
    {
        get => _spikeThresholdMs;
        set { _spikeThresholdMs = Math.Max(20, value); InvalidateVisual(); }
    }

    public bool ShowRefLine
    {
        get => _showRefLine;
        set { _showRefLine = value; InvalidateVisual(); }
    }

    public void UpdateSamples(IReadOnlyList<PingSample> samples, double spikeThresholdMs, bool showRefLine)
    {
        _samples.Clear();
        _samples.AddRange(samples);
        _spikeThresholdMs = Math.Max(20, spikeThresholdMs);
        _showRefLine = showRefLine;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth;
        double h = ActualHeight;
        if (w < 40 || h < 40) return;

        var th = AppSettingsService.CurrentTheme;
        const double padL = 38;
        const double padR = 12;
        const double padT = 12;
        const double padB = 18;
        double cw = w - padL - padR;
        double ch = h - padT - padB;
        if (cw <= 10 || ch <= 10) return;

        // Background
        var bgRect = new Rect(0, 0, w, h);
        dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(10, 11, 16)),
            new Pen(new SolidColorBrush(Color.FromRgb(32, 35, 48)), 1), bgRect, 10, 10);

        double maxMs = Math.Max(_spikeThresholdMs * 1.4, 120.0);
        foreach (var s in _samples)
        {
            if (s.TargetMs.HasValue && s.TargetMs.Value > maxMs) maxMs = s.TargetMs.Value * 1.15;
            if (_showRefLine && s.RefMs.HasValue && s.RefMs.Value > maxMs) maxMs = s.RefMs.Value * 1.15;
        }
        maxMs = Math.Min(Math.Ceiling(maxMs / 20.0) * 20.0, 600.0);

        var gridPen = new Pen(new SolidColorBrush(Color.FromArgb(40, 255, 255, 255)), 0.8);
        var labelBrush = new SolidColorBrush(Color.FromRgb(126, 134, 158));
        var monoTypeface = new Typeface("Consolas");
        double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;

        // Horizontal gridlines (0%, 50%, 100%)
        for (int i = 0; i <= 2; i++)
        {
            double frac = i / 2.0;
            double y = padT + ch * (1.0 - frac);
            dc.DrawLine(gridPen, new Point(padL, y), new Point(padL + cw, y));
            string txt = $"{(int)(maxMs * frac)}";
            var ft = new FormattedText(txt, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                monoTypeface, 9.5, labelBrush, dpi);
            dc.DrawText(ft, new Point(padL - ft.Width - 6, y - ft.Height / 2));
        }

        // Spike threshold dashed line
        double thrY = padT + ch * (1.0 - Math.Clamp(_spikeThresholdMs / maxMs, 0, 1));
        var thrPen = new Pen(new SolidColorBrush(Color.FromArgb(140, 251, 191, 36)), 1.0)
        {
            DashStyle = new DashStyle(new double[] { 4, 4 }, 0)
        };
        dc.DrawLine(thrPen, new Point(padL, thrY), new Point(padL + cw, thrY));
        var thrLbl = new FormattedText($"SPIKE {_spikeThresholdMs:0}ms", CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight, monoTypeface, 8.5, new SolidColorBrush(Color.FromArgb(190, 251, 191, 36)), dpi);
        dc.DrawText(thrLbl, new Point(padL + 6, Math.Max(padT, thrY - thrLbl.Height - 2)));

        if (_samples.Count == 0)
        {
            var emptyFt = new FormattedText(
                AppSettingsService.T("กด 'เริ่มวัดสด' เพื่อดูกราฟ Ping / Jitter / Packet Loss แบบต่อเนื่อง",
                                     "Click 'Start Live' to monitor real-time Ping / Jitter / Packet Loss"),
                CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                new Typeface("Segoe UI"), 11.5, new SolidColorBrush(Color.FromRgb(120, 128, 152)), dpi);
            dc.DrawText(emptyFt, new Point(padL + (cw - emptyFt.Width) / 2, padT + (ch - emptyFt.Height) / 2));
            return;
        }

        const int slots = 60;
        double stepX = cw / (slots - 1);
        int startOffset = Math.Max(0, slots - _samples.Count);

        Point PtFor(int idx, double ms)
        {
            double x = padL + (startOffset + idx) * stepX;
            double y = padT + ch * (1.0 - Math.Clamp(ms / maxMs, 0, 1));
            return new Point(x, y);
        }

        // Draw Packet Loss vertical red bars first
        var lossBrush = new SolidColorBrush(Color.FromArgb(55, 248, 113, 113));
        var lossDotBrush = new SolidColorBrush(Color.FromRgb(248, 113, 113));
        for (int i = 0; i < _samples.Count; i++)
        {
            if (!_samples[i].TargetMs.HasValue)
            {
                double x = padL + (startOffset + i) * stepX;
                dc.DrawRectangle(lossBrush, null, new Rect(x - 2.2, padT, 4.4, ch));
            }
        }

        // Optional Reference line (1.1.1.1)
        if (_showRefLine)
        {
            var refPen = new Pen(new SolidColorBrush(Color.FromArgb(150, 148, 163, 184)), 1.2)
            {
                DashStyle = new DashStyle(new double[] { 3, 3 }, 0)
            };
            Point? prevRef = null;
            for (int i = 0; i < _samples.Count; i++)
            {
                var rMs = _samples[i].RefMs;
                if (rMs.HasValue)
                {
                    var p = PtFor(i, rMs.Value);
                    if (prevRef.HasValue) dc.DrawLine(refPen, prevRef.Value, p);
                    prevRef = p;
                }
                else prevRef = null;
            }
        }

        // Target Ping line + subtle gradient area fill
        var mainColor = th.Main;
        var linePen = new Pen(new SolidColorBrush(mainColor), 2.0)
        {
            LineJoin = PenLineJoin.Round,
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round
        };
        var fillBrush = new LinearGradientBrush(
            Color.FromArgb(75, mainColor.R, mainColor.G, mainColor.B),
            Color.FromArgb(5, mainColor.R, mainColor.G, mainColor.B),
            new Point(0, 0), new Point(0, 1));

        var seg = new List<Point>();
        void FlushSegment()
        {
            if (seg.Count >= 2)
            {
                var geo = new StreamGeometry();
                using (var ctx = geo.Open())
                {
                    ctx.BeginFigure(new Point(seg[0].X, padT + ch), true, true);
                    foreach (var p in seg) ctx.LineTo(p, true, false);
                    ctx.LineTo(new Point(seg[^1].X, padT + ch), true, false);
                }
                geo.Freeze();
                dc.DrawGeometry(fillBrush, null, geo);

                var lineGeo = new StreamGeometry();
                using (var ctx = lineGeo.Open())
                {
                    ctx.BeginFigure(seg[0], false, false);
                    for (int k = 1; k < seg.Count; k++) ctx.LineTo(seg[k], true, false);
                }
                lineGeo.Freeze();
                dc.DrawGeometry(null, linePen, lineGeo);
            }
            seg.Clear();
        }

        for (int i = 0; i < _samples.Count; i++)
        {
            var ms = _samples[i].TargetMs;
            if (ms.HasValue) seg.Add(PtFor(i, ms.Value));
            else FlushSegment();
        }
        FlushSegment();

        // Draw Spike dots and Loss X markers on top
        var spikeBrush = new SolidColorBrush(Color.FromRgb(251, 191, 36));
        var spikeRing = new Pen(new SolidColorBrush(Color.FromRgb(20, 20, 26)), 1.0);
        for (int i = 0; i < _samples.Count; i++)
        {
            var s = _samples[i];
            if (!s.TargetMs.HasValue)
            {
                double x = padL + (startOffset + i) * stepX;
                dc.DrawEllipse(lossDotBrush, null, new Point(x, padT + 6), 3.0, 3.0);
            }
            else if (s.IsSpike)
            {
                var p = PtFor(i, s.TargetMs.Value);
                dc.DrawEllipse(spikeBrush, spikeRing, p, 3.6, 3.6);
            }
        }

        // Latest sample dot
        var last = _samples[^1];
        if (last.TargetMs.HasValue)
        {
            var lp = PtFor(_samples.Count - 1, last.TargetMs.Value);
            dc.DrawEllipse(new SolidColorBrush(th.Light), new Pen(new SolidColorBrush(Color.FromRgb(10, 11, 16)), 1.5), lp, 4.2, 4.2);
        }

        // Bottom time hint
        var leftTime = new FormattedText("-60s", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, monoTypeface, 8.5, labelBrush, dpi);
        var rightTime = new FormattedText("NOW", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, monoTypeface, 8.5, labelBrush, dpi);
        dc.DrawText(leftTime, new Point(padL, h - leftTime.Height - 3));
        dc.DrawText(rightTime, new Point(padL + cw - rightTime.Width, h - rightTime.Height - 3));
    }
}
