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
    public event Action<string>? ProfileRequested;
    public event Action<bool>? AutoBoostToggled;
    public event Action? BoostGameRequested;

    public HomeView()
    {
        InitializeComponent();
        LoadSpark.AccentColor = AppSettingsService.CurrentTheme.Main;
    }

    public void UpdateTelemetry(TelemetrySnapshot s, int totalTweaksOn)
    {
        TxtUptime.Text = s.UptimeText;
        TxtNetName.Text = s.NetName;

        // Top Bento Cards
        TxtCpuPct.Text = $"{s.CpuPercent}%";
        TxtCpuName.Text = s.CpuName;
        TxtCpuThreads.Text = $"{s.Threads}T · {s.ClockGhz:0.0}GHz";
        BarCpu.Value = s.CpuPercent;

        TxtRamPct.Text = $"{s.RamPercent}%";
        TxtRamSpec.Text = s.RamSpec;
        TxtRamDetail.Text = $"{s.RamUsedGb:0.0} / {s.RamTotalGb:0.0} GB";
        BarRam.Value = s.RamPercent;

        TxtGpuPct.Text = $"{s.GpuPercent}%";
        TxtGpuVram.Text = s.GpuTempC.HasValue
            ? $"{s.GpuTotalGb:0.#} GB · {s.GpuTempC.Value}°C"
            : $"{s.GpuUsedGb:0.0}/{s.GpuTotalGb:0.#} GB";
        TxtGpuName.Text = s.GpuName;
        BarGpu.Value = s.GpuPercent;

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
        Radar.GpuSubText = $"{s.GpuUsedGb:0.0} / {s.GpuTotalGb:0.#} GB";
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

    private void BtnBoost_Click(object sender, RoutedEventArgs e) => BoostRequested?.Invoke();
    private void BtnTweaks_Click(object sender, RoutedEventArgs e) => TweaksRequested?.Invoke();
    private void BtnLog_Click(object sender, RoutedEventArgs e) => LogRequested?.Invoke();
    private void BtnProfEsports_Click(object sender, RoutedEventArgs e) => ProfileRequested?.Invoke("esports");
    private void BtnProfBalanced_Click(object sender, RoutedEventArgs e) => ProfileRequested?.Invoke("balanced");
    private void BtnProfReset_Click(object sender, RoutedEventArgs e) => ProfileRequested?.Invoke("reset");
    private void TglAutoBoost_Click(object sender, RoutedEventArgs e) => AutoBoostToggled?.Invoke(TglAutoBoost.IsChecked == true);
    private void BtnBoostGame_Click(object sender, RoutedEventArgs e) => BoostGameRequested?.Invoke();
}
