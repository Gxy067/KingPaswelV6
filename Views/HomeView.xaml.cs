using System.Windows;
using System.Windows.Controls;
using KingPaswel.Services;

namespace KingPaswel.Views;

public partial class HomeView : UserControl
{
    private readonly List<double> _loadHistory = new();
    private readonly List<double> _netHistory = new();

    public event Action? BoostRequested;
    public event Action? TweaksRequested;
    public event Action? LogRequested;
    public event Action? BenchmarkRequested;
    public event Action? DiagnoseRequested;
    public event Action<string>? ProfileRequested;
    public event Action<bool>? AutoBoostToggled;
    public event Action? BoostGameRequested;

    public HomeView()
    {
        InitializeComponent();
        LoadSpark.UseThemeAccent = true;
        ApplyLanguage();
    }

    public void ApplyLanguage()
    {
        TxtBtnBoost.Text = AppSettingsService.T("บูสต์ด่วน", "QUICK BOOST");
        TxtBtnTweaks.Text = AppSettingsService.T("ปรับจูน", "TWEAKS");
        TxtBtnDiag.Text = AppSettingsService.T("วิเคราะห์", "DIAGNOSE");
        TxtBtnBench.Text = AppSettingsService.T("วัดผล", "BENCH");
        TxtBtnLog.Text = AppSettingsService.T("บันทึก", "LOG");
        TxtPerfTitle.Text = AppSettingsService.T("ติดตามประสิทธิภาพระบบ", "PERFORMANCE MONITOR");
        TxtPerfSub.Text = AppSettingsService.T("กราฟการใช้งานระบบย้อนหลัง 60 วินาที", "60-second system utilization curve");
        TxtTasksTitle.Text = AppSettingsService.T("โปรเซสที่ใช้ CPU สูงสุด", "ACTIVE PROCESSES");
        BtnProfEsports.Content = AppSettingsService.T("อีสปอร์ต", "ESPORTS");
        BtnProfBalanced.Content = AppSettingsService.T("สมดุล", "BALANCED");
        BtnProfReset.Content = AppSettingsService.T("คืนค่าเริ่มต้น", "SAFE RESET");
        BtnBoostGame.Content = AppSettingsService.T("บูสต์เกม", "BOOST GAME");
    }

    public void UpdateTelemetry(TelemetrySnapshot s, int totalTweaksOn)
    {
        TxtUptime.Text = s.UptimeText;
        TxtNetName.Text = s.NetName;

        // Top Bento Cards
        TxtCpuPct.Text = $"{s.CpuPercent}%";
        TxtCpuName.Text = s.CpuName;
        TxtCpuThreads.Text = $"{s.Threads}T · {s.ClockGhz:0.00}GHz";
        TxtCpuTemp.Text = s.CpuTempC.HasValue ? $"{s.CpuTempC.Value}°C" : "";
        TxtCpuTemp.Visibility = s.CpuTempC.HasValue ? Visibility.Visible : Visibility.Collapsed;
        TxtCpuTemp.Foreground = TempBrush(s.CpuTempC);
        BarCpu.Value = s.CpuPercent;

        TxtRamPct.Text = $"{s.RamPercent}%";
        TxtRamSpec.Text = s.RamSpec;
        TxtRamDetail.Text = $"{s.RamUsedGb:0.0} / {s.RamTotalGb:0.0} GB";
        BarRam.Value = s.RamPercent;

        TxtGpuPct.Text = $"{s.GpuPercent}%";
        TxtGpuVram.Text = $"{s.GpuUsedGb:0.0}/{s.GpuTotalGb:0.#} GB";
        TxtGpuTemp.Text = s.GpuTempC.HasValue ? $"{s.GpuTempC.Value}°C" : "";
        TxtGpuTemp.ToolTip = string.IsNullOrEmpty(s.GpuTempSource) ? null : $"Source: {s.GpuTempSource}";
        TxtGpuTemp.Foreground = TempBrush(s.GpuTempC);
        TxtGpuName.Text = s.GpuName;
        BarGpu.Value = s.GpuPercent;

        // Thermal & Throttle Status Pill
        UpdateThermalBadge(s);

        string freeTxt = s.DiskFreeGb < 10 ? $"{s.DiskFreeGb:0.0} GB free" : $"{s.DiskFreeGb:0} GB free";
        TxtDiskPct.Text = $"{s.DiskPercent}%";
        TxtDiskFree.Text = $"{s.SystemDriveLetter} {freeTxt}";
        TxtDiskName.Text = s.DiskName;
        BarDisk.Value = s.DiskPercent;

        // Radar HUD
        Radar.TotalPercent = s.TotalSystemPercent;
        Radar.CpuPercent = s.CpuPercent;
        Radar.CpuSubText = $"{s.Threads}T | {s.ClockGhz:0.00} GHz";
        Radar.RamPercent = s.RamPercent;
        Radar.RamSubText = $"{s.RamUsedGb:0.0} / {s.RamTotalGb:0.0} GB";
        Radar.GpuPercent = s.GpuPercent;
        Radar.GpuSubText = s.GpuTempC.HasValue
            ? $"{s.GpuUsedGb:0.0}/{s.GpuTotalGb:0.#} GB · {s.GpuTempC}°C"
            : $"{s.GpuUsedGb:0.0} / {s.GpuTotalGb:0.#} GB";
        Radar.DiskPercent = s.DiskPercent;
        Radar.DiskSubText = $"{s.SystemDriveLetter} {freeTxt}";

        // Load History
        if (_loadHistory.Count == 0)
        {
            for (int i = 0; i < 59; i++) _loadHistory.Add(Math.Max(1, s.TotalSystemPercent));
        }
        _loadHistory.Add(s.TotalSystemPercent);
        if (_loadHistory.Count > 60) _loadHistory.RemoveAt(0);
        LoadSpark.UpdateValues(_loadHistory, 100.0);
        TxtPeak.Text = $"PEAK {(int)_loadHistory.Max()}%";
        TxtAvg.Text = $"AVG {(int)_loadHistory.Average()}%";

        // Net History
        if (_netHistory.Count == 0)
        {
            for (int i = 0; i < 39; i++) _netHistory.Add(0);
        }
        _netHistory.Add(s.NetDownKbps + s.NetUpKbps);
        if (_netHistory.Count > 40) _netHistory.RemoveAt(0);
        NetSpark.UpdateValues(_netHistory, Math.Max(40, _netHistory.Max()));
        TxtNetDown.Text = $"↓ {s.NetDownKbps:0} Kbps";
        TxtNetUp.Text = $"↑ {s.NetUpKbps:0} Kbps";

        // Active Processes & Stats
        TopTasksList.ItemsSource = s.TopTasks;
        TxtStatClock.Text = $"{s.ClockGhz:0.00} GHz";
        TxtStatTimer.Text = $"{s.TimerMs:0.0} ms";
        TxtStatPlan.Text = s.PowerPlanName;
        TxtStatTweaks.Text = $"{totalTweaksOn} ON";
    }

    public void RefreshTheme()
    {
        var th = AppSettingsService.CurrentTheme;
        LoadSpark.AccentColor = th.Main;
        LoadSpark.InvalidateVisual();
        NetSpark.InvalidateVisual();
        Radar.InvalidateVisual();
    }

    public void UpdateGameStatus(string text, bool active)
    {
        TxtGameStatus.Text = text;
        TxtGameStatus.Foreground = new System.Windows.Media.SolidColorBrush(
            active ? System.Windows.Media.Color.FromRgb(74, 222, 128) : System.Windows.Media.Color.FromRgb(164, 170, 191));
    }

    public void SetAutoBoostChecked(bool value) => TglAutoBoost.IsChecked = value;
    public void SimulateRadarHover(string? sector) => Radar.SetHoveredSectorForTest(sector, instant: true);
    public string? RadarHoveredSector => Radar.HoveredSector;

    private static System.Windows.Media.SolidColorBrush TempBrush(int? tempC)
    {
        if (!tempC.HasValue) return new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(148, 163, 184));
        if (tempC.Value >= 90) return new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(248, 113, 113));
        if (tempC.Value >= 80) return new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(251, 146, 60));
        if (tempC.Value >= 68) return new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(250, 204, 21));
        return new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(74, 222, 128));
    }

    private void UpdateThermalBadge(TelemetrySnapshot s)
    {
        var (bg, bd, fg, txt) = s.ThrottleState switch
        {
            "THROTTLE" => (
                System.Windows.Media.Color.FromRgb(0x3B, 0x11, 0x11),
                System.Windows.Media.Color.FromRgb(0xEF, 0x44, 0x44),
                System.Windows.Media.Color.FromRgb(0xFC, 0xA5, 0xA5),
                "⚠ THROTTLE"),
            "HOT" => (
                System.Windows.Media.Color.FromRgb(0x33, 0x1D, 0x0A),
                System.Windows.Media.Color.FromRgb(0xF9, 0x73, 0x16),
                System.Windows.Media.Color.FromRgb(0xFD, 0xBA, 0x74),
                $"HOT {Math.Max(s.CpuTempC ?? 0, s.GpuTempC ?? 0)}°C"),
            "WARM" => (
                System.Windows.Media.Color.FromRgb(0x2B, 0x24, 0x0B),
                System.Windows.Media.Color.FromRgb(0xEA, 0xB3, 0x08),
                System.Windows.Media.Color.FromRgb(0xFD, 0xE0, 0x47),
                $"WARM {Math.Max(s.CpuTempC ?? 0, s.GpuTempC ?? 0)}°C"),
            _ => (
                System.Windows.Media.Color.FromRgb(0x13, 0x25, 0x1B),
                System.Windows.Media.Color.FromRgb(0x22, 0xC5, 0x5E),
                System.Windows.Media.Color.FromRgb(0x4A, 0xDE, 0x80),
                FormatOkTemps(s))
        };

        ThermalBadge.Background = new System.Windows.Media.SolidColorBrush(bg);
        ThermalBadge.BorderBrush = new System.Windows.Media.SolidColorBrush(bd);
        TxtThermalBadge.Foreground = new System.Windows.Media.SolidColorBrush(fg);
        TxtThermalBadge.Text = txt;
        ThermalBadge.ToolTip = string.IsNullOrEmpty(s.GpuTempSource)
            ? s.ThrottleReason
            : $"{s.ThrottleReason} | GPU Sensor: {s.GpuTempSource}";
    }

    private static string FormatOkTemps(TelemetrySnapshot s)
    {
        if (s.CpuTempC.HasValue && s.GpuTempC.HasValue)
            return $"CPU {s.CpuTempC}°C · GPU {s.GpuTempC}°C";
        if (s.GpuTempC.HasValue)
            return $"GPU {s.GpuTempC}°C";
        if (s.CpuTempC.HasValue)
            return $"CPU {s.CpuTempC}°C";
        return $"PERF {s.CpuPerfPercent}%";
    }

    private void BtnBoost_Click(object sender, RoutedEventArgs e) => BoostRequested?.Invoke();
    private void BtnTweaks_Click(object sender, RoutedEventArgs e) => TweaksRequested?.Invoke();
    private void BtnBenchmark_Click(object sender, RoutedEventArgs e) => BenchmarkRequested?.Invoke();
    private void BtnDiagnose_Click(object sender, RoutedEventArgs e) => DiagnoseRequested?.Invoke();
    private void BtnLog_Click(object sender, RoutedEventArgs e) => LogRequested?.Invoke();
    private void BtnProfEsports_Click(object sender, RoutedEventArgs e) => ProfileRequested?.Invoke("esports");
    private void BtnProfBalanced_Click(object sender, RoutedEventArgs e) => ProfileRequested?.Invoke("balanced");
    private void BtnProfReset_Click(object sender, RoutedEventArgs e) => ProfileRequested?.Invoke("reset");
    private void TglAutoBoost_Click(object sender, RoutedEventArgs e) => AutoBoostToggled?.Invoke(TglAutoBoost.IsChecked == true);
    private void BtnBoostGame_Click(object sender, RoutedEventArgs e) => BoostGameRequested?.Invoke();
}
