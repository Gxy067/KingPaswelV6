using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using KingPaswel.Models;
using KingPaswel.Services;

namespace KingPaswel.Views;

public partial class CleanupView : UserControl
{
    private readonly CleanupService _cleanup;
    private readonly StandbyMemoryService _standby;
    private readonly UpdatePauseService _updatePause = new();
    private readonly ObservableCollection<CleanupItem> _items = new();
    private bool _scannedOnce;

    public event Action<string>? LogMessage;

    public int ItemCount => _items.Count;
    public IReadOnlyList<CleanupItem> Items => _items;

    public CleanupView(CleanupService cleanup, StandbyMemoryService standby)
    {
        InitializeComponent();
        _cleanup = cleanup;
        _standby = standby;
        foreach (var it in _cleanup.CreateItems()) _items.Add(it);
        CleanupList.ItemsSource = _items;

        TglAutoPurge.IsChecked = AppSettingsService.Current.StandbyAutoPurge;
        RefreshThresholdVisuals();
        RefreshPauseStates();
        UpdateFooter();
    }

    public void RefreshPauseStates()
    {
        bool wuPaused = _updatePause.IsWindowsUpdatePaused();
        bool stPaused = _updatePause.IsStoreAutoUpdatePaused();
        TglPauseWu.IsChecked = wuPaused;
        TglPauseStore.IsChecked = stPaused;
        TxtWuStatus.Text = wuPaused ? "สถานะ: พักอัปเดตชั่วคราวอยู่ (Paused)" : "กันดึงเน็ต / กิน CPU เบื้องหลังตอนเล่นเกม";
        TxtStoreStatus.Text = stPaused ? "สถานะ: ปิดอัปเดตอัตโนมัติอยู่ (Paused)" : "ปิดการดาวน์โหลดอัปเดตแอพ Store อัตโนมัติ";
    }

    public void RefreshTheme()
    {
        RefreshThresholdVisuals();
    }

    private void RefreshThresholdVisuals()
    {
        int thr = AppSettingsService.Current.StandbyThresholdMb;
        BtnThr1024.Style = (Style)FindResource(thr == 1024 ? "PrimaryAmberButton" : "DarkGlassButton");
        BtnThr2048.Style = (Style)FindResource(thr == 2048 ? "PrimaryAmberButton" : "DarkGlassButton");
        BtnThr4096.Style = (Style)FindResource(thr == 4096 ? "PrimaryAmberButton" : "DarkGlassButton");
        BtnThr6144.Style = (Style)FindResource(thr == 6144 ? "PrimaryAmberButton" : "DarkGlassButton");
    }

    public void UpdateMemory(TelemetrySnapshot s)
    {
        TxtMemSummary.Text = $"ใช้อยู่ {s.RamUsedGb:0.0} / {s.RamTotalGb:0.0} GB ({s.RamPercent}%) · ว่าง {s.RamFreeMb:N0} MB";
        BarMem.Value = s.RamPercent;

        var perf = _standby.QueryMemory();
        int thr = AppSettingsService.Current.StandbyThresholdMb;
        TxtStandbyInfo.Text = $"Available: {perf.PhysicalAvailableMb:N0} MB · System Cache: {perf.SystemCacheMb:N0} MB · Threshold: < {thr:N0} MB";
    }

    public async void EnsureScanned()
    {
        if (_scannedOnce) return;
        _scannedOnce = true;
        await RunScanAsync();
    }

    private async Task RunScanAsync()
    {
        BtnScan.IsEnabled = false;
        BtnClean.IsEnabled = false;
        LogMessage?.Invoke("กำลังสแกนไฟล์ขยะ...");
        await _cleanup.ScanAllAsync(_items);
        UpdateFooter();
        LogMessage?.Invoke($"สแกนเสร็จสิ้น - พบไฟล์ขยะ {CleanupItem.FormatBytes(_items.Sum(i => i.SizeBytes))}");
        BtnScan.IsEnabled = true;
        BtnClean.IsEnabled = true;
    }

    public async Task<long> RunScanForTestAsync()
    {
        await _cleanup.ScanAllAsync(_items);
        UpdateFooter();
        return _items.Sum(i => i.SizeBytes);
    }

    private void UpdateFooter()
    {
        long total = _items.Sum(i => i.SizeBytes);
        var selected = _items.Where(i => i.IsEnabled).ToList();
        TxtCleanupFooter.Text = $"ขยะทั้งหมด {CleanupItem.FormatBytes(total)} · ที่เลือก {selected.Count} รายการ = {CleanupItem.FormatBytes(selected.Sum(i => i.SizeBytes))}";
    }

    private void Toggle_Click(object sender, RoutedEventArgs e) => UpdateFooter();
    private async void BtnScan_Click(object sender, RoutedEventArgs e) => await RunScanAsync();

    private async void BtnClean_Click(object sender, RoutedEventArgs e)
    {
        if (!_items.Any(i => i.IsEnabled))
        {
            LogMessage?.Invoke("ไม่ได้เลือกรายการไฟล์ขยะที่ต้องการล้าง");
            return;
        }
        BtnScan.IsEnabled = false;
        BtnClean.IsEnabled = false;
        LogMessage?.Invoke("กำลังล้างไฟล์ขยะที่เลือก...");
        long freed = await _cleanup.CleanSelectedAsync(_items);
        await _cleanup.ScanAllAsync(_items);
        UpdateFooter();
        LogMessage?.Invoke($"ล้างไฟล์ขยะเสร็จแล้ว - ได้พื้นที่คืน {CleanupItem.FormatBytes(freed)}");
        BtnScan.IsEnabled = true;
        BtnClean.IsEnabled = true;
    }

    private void BtnReduceRam_Click(object sender, RoutedEventArgs e)
    {
        var (freedMb, trimmed) = _cleanup.ReduceMemory();
        LogMessage?.Invoke($"คืนแรมสำเร็จ - ปรับ working set {trimmed} โปรเซส (คืนได้ {freedMb} MB)");
    }

    private void TglAutoPurge_Click(object sender, RoutedEventArgs e)
    {
        bool on = TglAutoPurge.IsChecked == true;
        AppSettingsService.Current.StandbyAutoPurge = on;
        AppSettingsService.Save();
        TxtStandbyFeedback.Text = on
            ? $"เปิด Auto Purge Standby List เมื่อ RAM ว่าง < {AppSettingsService.Current.StandbyThresholdMb:N0} MB แล้ว"
            : "ปิด Auto Purge Standby List แล้ว";
        LogMessage?.Invoke(TxtStandbyFeedback.Text);
    }

    private void BtnThreshold_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button b && int.TryParse(b.Tag?.ToString(), out int mb))
        {
            AppSettingsService.Current.StandbyThresholdMb = mb;
            AppSettingsService.Save();
            RefreshThresholdVisuals();
            TxtStandbyFeedback.Text = $"ตั้งเกณฑ์ Auto Purge เป็น RAM ว่าง < {mb:N0} MB";
        }
    }

    private void BtnPurgeStandby_Click(object sender, RoutedEventArgs e)
    {
        var (_, _, msg) = _standby.PurgeStandbyList();
        TxtStandbyFeedback.Text = msg;
        LogMessage?.Invoke(msg);
    }

    private void TglPauseWu_Click(object sender, RoutedEventArgs e)
    {
        bool wantPause = TglPauseWu.IsChecked == true;
        var (ok, msg) = _updatePause.SetWindowsUpdatePaused(wantPause);
        if (!ok) TglPauseWu.IsChecked = !wantPause;
        RefreshPauseStates();
        LogMessage?.Invoke(msg);
    }

    private void TglPauseStore_Click(object sender, RoutedEventArgs e)
    {
        bool wantPause = TglPauseStore.IsChecked == true;
        var (ok, msg) = _updatePause.SetStoreAutoUpdatePaused(wantPause);
        if (!ok) TglPauseStore.IsChecked = !wantPause;
        RefreshPauseStates();
        LogMessage?.Invoke(msg);
    }
}
