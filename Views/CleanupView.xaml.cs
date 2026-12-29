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
    private readonly BackupManagerService _backupMgr;
    private readonly BenchmarkService _bench;
    private readonly ObservableCollection<CleanupItem> _items = new();
    private readonly ObservableCollection<BackupRecordItem> _backupRecords = new();
    private readonly ObservableCollection<BackupSnapshotFile> _snapshots = new();
    private readonly ObservableCollection<SystemRestorePointItem> _restorePoints = new();
    private bool _scannedOnce;
    private bool _backupLoadedOnce;
    private string _activeTab = "cleanup"; // cleanup | disk | debloat | backup | bench | repair

    public event Action<string>? LogMessage;
    public event Action? BackupsChanged;
    public event Action<string>? ReportExportRequested; // "txt" | "html" | "copy"

    public int ItemCount => _items.Count;
    public IReadOnlyList<CleanupItem> Items => _items;
    public int BackupRecordCount => _backupRecords.Count;
    public int SnapshotCount => _snapshots.Count;
    public int RestorePointCount => _restorePoints.Count;
    public int DiskDriveCount => PanelDisk.DriveCount;
    public Task ScanDebloaterForTestAsync() => PanelDebloat.ScanAsync();
    public int DebloaterAppCount => PanelDebloat.AppCount;
    public int DebloaterInstalledCount => PanelDebloat.InstalledCount;
    public int RepairActionCount => PanelRepair.RepairCount;

    public CleanupView(CleanupService cleanup, StandbyMemoryService standby, BackupManagerService backupMgr, BenchmarkService bench)
    {
        InitializeComponent();
        _cleanup = cleanup;
        _standby = standby;
        _backupMgr = backupMgr;
        _bench = bench;
        foreach (var it in _cleanup.CreateItems()) _items.Add(it);
        CleanupList.ItemsSource = _items;
        BackupRecordList.ItemsSource = _backupRecords;
        SnapshotList.ItemsSource = _snapshots;
        RestorePointList.ItemsSource = _restorePoints;

        PanelDisk.LogMessage += msg => LogMessage?.Invoke(msg);
        PanelDebloat.LogMessage += msg => LogMessage?.Invoke(msg);
        PanelRepair.LogMessage += msg => LogMessage?.Invoke(msg);
        PanelRepair.ExportRequested += fmt => ReportExportRequested?.Invoke(fmt);

        TglAutoPurge.IsChecked = AppSettingsService.Current.StandbyAutoPurge;
        TglAutoClean.IsChecked = AppSettingsService.Current.AutoCleanEnabled;
        ChkAutoCleanSilent.IsChecked = AppSettingsService.Current.AutoCleanSilent;
        TglLowDisk.IsChecked = AppSettingsService.Current.LowDiskAlertEnabled;
        ApplyLanguage();
        RefreshThresholdVisuals();
        RefreshAutoMaintenanceVisuals();
        RefreshPauseStates();
        RefreshBenchmarkUI();
        UpdateFooter();
    }

    public void SwitchTab(string tabId)
    {
        _activeTab = tabId;
        bool isCleanup = tabId == "cleanup";
        bool isDisk = tabId == "disk";
        bool isDebloat = tabId == "debloat";
        bool isBackup = tabId == "backup";
        bool isBench = tabId == "bench";
        bool isRepair = tabId == "repair";

        PanelCleanup.Visibility = isCleanup ? Visibility.Visible : Visibility.Collapsed;
        CleanupActionBar.Visibility = isCleanup ? Visibility.Visible : Visibility.Collapsed;
        PanelDisk.Visibility = isDisk ? Visibility.Visible : Visibility.Collapsed;
        PanelDebloat.Visibility = isDebloat ? Visibility.Visible : Visibility.Collapsed;
        PanelBackup.Visibility = isBackup ? Visibility.Visible : Visibility.Collapsed;
        BackupActionBar.Visibility = isBackup ? Visibility.Visible : Visibility.Collapsed;
        PanelBench.Visibility = isBench ? Visibility.Visible : Visibility.Collapsed;
        BenchActionBar.Visibility = isBench ? Visibility.Visible : Visibility.Collapsed;
        PanelRepair.Visibility = isRepair ? Visibility.Visible : Visibility.Collapsed;

        TabBtnCleanup.Style = (Style)FindResource(isCleanup ? "PrimaryAmberButton" : "DarkGlassButton");
        TabBtnDisk.Style = (Style)FindResource(isDisk ? "PrimaryAmberButton" : "DarkGlassButton");
        TabBtnDebloat.Style = (Style)FindResource(isDebloat ? "PrimaryAmberButton" : "DarkGlassButton");
        TabBtnBackup.Style = (Style)FindResource(isBackup ? "PrimaryAmberButton" : "DarkGlassButton");
        TabBtnBench.Style = (Style)FindResource(isBench ? "PrimaryAmberButton" : "DarkGlassButton");
        TabBtnRepair.Style = (Style)FindResource(isRepair ? "PrimaryAmberButton" : "DarkGlassButton");

        if (isBackup && !_backupLoadedOnce)
        {
            _backupLoadedOnce = true;
            _ = RefreshBackupTabAsync();
        }
        else if (isBackup)
        {
            RefreshBackupJsonAndSnapshots();
        }
        else if (isBench)
        {
            RefreshBenchmarkUI();
        }
        else if (isDebloat)
        {
            PanelDebloat.EnsureLoaded();
        }
    }

    public void ApplyLanguage()
    {
        TxtHeaderEyebrow.Text = AppSettingsService.T("บำรุงรักษาระบบ", "SYSTEM MAINTENANCE");
        TxtHeaderTitle.Text = AppSettingsService.T("Cleanup & บำรุงรักษา", "Cleanup & Maintenance");
        BtnScan.Content = AppSettingsService.T("สแกนไฟล์", "Scan Junk");
        BtnClean.Content = AppSettingsService.T("ล้างไฟล์", "Clean Now");
        BtnRefreshBackup.Content = AppSettingsService.T("รีเฟรชรายการ", "Refresh");
        BtnCreateRp.Content = AppSettingsService.T("+ สร้าง Restore Point", "+ Restore Point");
        BtnBenchReset.Content = AppSettingsService.T("รีเซ็ตค่าเทียบ", "Reset");
        BtnBenchRun.Content = AppSettingsService.T("▶ รัน Quick Benchmark", "▶ Run Benchmark");
        BtnReduceRam.Content = AppSettingsService.T("คืนแรมทันที", "Boost RAM");
        BtnPurgeStandby.Content = AppSettingsService.T("ล้าง Standby ทันที", "Purge Standby");
        TabBtnCleanup.Content = AppSettingsService.T("ล้างขยะ & ISLC", "Cleanup & ISLC");
        TabBtnDisk.Content = AppSettingsService.T("วิเคราะห์พื้นที่", "Disk Analyzer");
        TabBtnDebloat.Content = AppSettingsService.T("ถอนแอพแถม", "Debloater");
        TabBtnBackup.Content = AppSettingsService.T("Backup & จุดกู้คืน", "Backup & RP");
        TabBtnBench.Content = AppSettingsService.T("วัดผลเทียบ", "Benchmark");
        TabBtnRepair.Content = AppSettingsService.T("ซ่อม & รายงาน", "Repair & Report");
        PanelDisk.ApplyLanguage();
        PanelDebloat.ApplyLanguage();
        PanelRepair.ApplyLanguage();
        RefreshPauseStates();
        RefreshAutoMaintenanceVisuals();
        UpdateFooter();
    }

    public void RefreshAutoMaintenanceVisuals()
    {
        var cfg = AppSettingsService.Current;
        TxtAutoCleanHdr.Text = AppSettingsService.T("ล้าง Temp อัตโนมัติ & แจ้งเตือนพื้นที่ C:", "Scheduled Auto-Clean & Low Disk Alert");
        TxtAutoCleanStatus.Text = AutoMaintenanceService.GetScheduleSummary();
        BtnRunAutoCleanNow.Content = AppSettingsService.T("ล้าง Temp เลย", "Clean Temp Now");
        TxtIntervalLbl.Text = AppSettingsService.T("รอบการล้าง:", "Interval:");
        BtnInt3.Content = AppSettingsService.T("3 วัน", "3d");
        BtnInt7.Content = AppSettingsService.T("7 วัน", "7d");
        BtnInt14.Content = AppSettingsService.T("14 วัน", "14d");
        BtnInt30.Content = AppSettingsService.T("30 วัน", "30d");
        ChkAutoCleanSilent.Content = AppSettingsService.T(
            "ล้าง Temp/Crash/Thumb อัตโนมัติ (ไม่ติ๊ก = แจ้งเตือนอย่างเดียว)",
            "Silently clean Temp/Crash/Thumb (unchecked = remind only)");
        TxtLowDiskHdr.Text = AppSettingsService.T(
            "แจ้งเตือน System Tray เมื่อไดรฟ์ C: ใกล้เต็ม",
            "System Tray Low Disk Alert (C:)");

        double? freeGb = AutoMaintenanceService.GetSystemDriveFreeGb();
        TxtLowDiskStatus.Text = freeGb.HasValue
            ? AppSettingsService.T(
                $"พื้นที่ว่างปัจจุบัน: C: {freeGb.Value:0.0} GB · เกณฑ์แจ้งเตือน < {cfg.LowDiskThresholdGb} GB",
                $"Current free: C: {freeGb.Value:0.0} GB · Alert below {cfg.LowDiskThresholdGb} GB")
            : "—";

        BtnInt3.Style = (Style)FindResource(cfg.AutoCleanIntervalDays == 3 ? "PrimaryAmberButton" : "DarkGlassButton");
        BtnInt7.Style = (Style)FindResource(cfg.AutoCleanIntervalDays == 7 ? "PrimaryAmberButton" : "DarkGlassButton");
        BtnInt14.Style = (Style)FindResource(cfg.AutoCleanIntervalDays == 14 ? "PrimaryAmberButton" : "DarkGlassButton");
        BtnInt30.Style = (Style)FindResource(cfg.AutoCleanIntervalDays == 30 ? "PrimaryAmberButton" : "DarkGlassButton");

        BtnDisk5.Style = (Style)FindResource(cfg.LowDiskThresholdGb == 5 ? "PrimaryAmberButton" : "DarkGlassButton");
        BtnDisk10.Style = (Style)FindResource(cfg.LowDiskThresholdGb == 10 ? "PrimaryAmberButton" : "DarkGlassButton");
        BtnDisk15.Style = (Style)FindResource(cfg.LowDiskThresholdGb == 15 ? "PrimaryAmberButton" : "DarkGlassButton");
        BtnDisk20.Style = (Style)FindResource(cfg.LowDiskThresholdGb == 20 ? "PrimaryAmberButton" : "DarkGlassButton");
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
        RefreshAutoMaintenanceVisuals();
        PanelDisk.RefreshTheme();
        TabBtnCleanup.Style = (Style)FindResource(_activeTab == "cleanup" ? "PrimaryAmberButton" : "DarkGlassButton");
        TabBtnDisk.Style = (Style)FindResource(_activeTab == "disk" ? "PrimaryAmberButton" : "DarkGlassButton");
        TabBtnDebloat.Style = (Style)FindResource(_activeTab == "debloat" ? "PrimaryAmberButton" : "DarkGlassButton");
        TabBtnBackup.Style = (Style)FindResource(_activeTab == "backup" ? "PrimaryAmberButton" : "DarkGlassButton");
        TabBtnBench.Style = (Style)FindResource(_activeTab == "bench" ? "PrimaryAmberButton" : "DarkGlassButton");
        TabBtnRepair.Style = (Style)FindResource(_activeTab == "repair" ? "PrimaryAmberButton" : "DarkGlassButton");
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

    private void TabBtn_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button b && b.Tag is string tab)
            SwitchTab(tab);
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

    // === SCHEDULED AUTO-CLEAN & LOW DISK ALERT ===
    private void TglAutoClean_Click(object sender, RoutedEventArgs e)
    {
        bool on = TglAutoClean.IsChecked == true;
        AppSettingsService.Current.AutoCleanEnabled = on;
        AppSettingsService.Save();
        RefreshAutoMaintenanceVisuals();
        LogMessage?.Invoke(on
            ? $"เปิด Scheduled Auto-Clean ทุก {AppSettingsService.Current.AutoCleanIntervalDays} วันแล้ว"
            : "ปิด Scheduled Auto-Clean แล้ว");
    }

    private void ChkAutoCleanSilent_Click(object sender, RoutedEventArgs e)
    {
        AppSettingsService.Current.AutoCleanSilent = ChkAutoCleanSilent.IsChecked == true;
        AppSettingsService.Save();
        RefreshAutoMaintenanceVisuals();
    }

    private void BtnCleanInterval_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button b && int.TryParse(b.Tag?.ToString(), out int days))
        {
            AppSettingsService.Current.AutoCleanIntervalDays = days;
            AppSettingsService.Save();
            RefreshAutoMaintenanceVisuals();
            LogMessage?.Invoke($"ตั้งรอบ Auto-Clean เป็นทุก {days} วัน");
        }
    }

    private async void BtnRunAutoCleanNow_Click(object sender, RoutedEventArgs e)
    {
        BtnRunAutoCleanNow.IsEnabled = false;
        try
        {
            var svc = new AutoMaintenanceService();
            long freed = await svc.RunSafeScheduledCleanAsync(_cleanup);
            RefreshAutoMaintenanceVisuals();
            LogMessage?.Invoke($"Auto-Clean (Safe Temp): ล้างเสร็จแล้ว ได้พื้นที่คืน {CleanupItem.FormatBytes(freed)}");
        }
        finally
        {
            BtnRunAutoCleanNow.IsEnabled = true;
        }
    }

    private void TglLowDisk_Click(object sender, RoutedEventArgs e)
    {
        bool on = TglLowDisk.IsChecked == true;
        AppSettingsService.Current.LowDiskAlertEnabled = on;
        AppSettingsService.Save();
        RefreshAutoMaintenanceVisuals();
        LogMessage?.Invoke(on
            ? $"เปิดแจ้งเตือนพื้นที่ C: ต่ำกว่า {AppSettingsService.Current.LowDiskThresholdGb} GB แล้ว"
            : "ปิดแจ้งเตือนพื้นที่ C: ใกล้เต็มแล้ว");
    }

    private void BtnDiskThr_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button b && int.TryParse(b.Tag?.ToString(), out int gb))
        {
            AppSettingsService.Current.LowDiskThresholdGb = gb;
            AppSettingsService.Save();
            RefreshAutoMaintenanceVisuals();
            LogMessage?.Invoke($"ตั้งเกณฑ์แจ้งเตือนพื้นที่ C: เป็น < {gb} GB");
        }
    }

    // === TAB 2: BACKUP & RESTORE POINT MANAGER ===

    public async Task RefreshBackupTabAsync()
    {
        RefreshBackupJsonAndSnapshots();
        TxtShadowStorage.Text = "กำลังตรวจสอบพื้นที่ Restore Points บนไดรฟ์ C:...";
        TxtRpNote.Text = "";
        BtnRefreshBackup.IsEnabled = false;
        try
        {
            var (points, storage, note) = await _backupMgr.QuerySystemRestorePointsAsync();
            _restorePoints.Clear();
            foreach (var p in points) _restorePoints.Add(p);
            TxtShadowStorage.Text = storage.Summary;
            TxtRpNote.Text = !string.IsNullOrEmpty(note)
                ? note
                : (points.Count == 0 ? "ไม่พบ System Restore Point บนเครื่อง" : $"พบทั้งหมด {points.Count} จุด — กด 'ลบจุดเก่า' เพื่อคืนพื้นที่ไดรฟ์ C:");
        }
        finally
        {
            BtnRefreshBackup.IsEnabled = true;
        }
    }

    public void RefreshBackupJsonAndSnapshots()
    {
        var (cnt, bytes, mod) = _backupMgr.GetBackupJsonMeta();
        TxtBackupJsonMeta.Text = cnt > 0
            ? $"{cnt} รายการ · {bytes / 1024.0:0.0} KB · อัปเดตล่าสุด {mod:dd/MM/yyyy HH:mm}"
            : "ยังไม่มีรายการใน backup.json (ระบบจะบันทึกอัตโนมัติก่อนแก้ Registry)";

        _backupRecords.Clear();
        foreach (var r in _backupMgr.LoadBackupEntries()) _backupRecords.Add(r);

        _snapshots.Clear();
        foreach (var s in _backupMgr.ListSnapshots()) _snapshots.Add(s);
        TxtSnapshotEmpty.Visibility = _snapshots.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private async void BtnRefreshBackup_Click(object sender, RoutedEventArgs e)
    {
        await RefreshBackupTabAsync();
        LogMessage?.Invoke("รีเฟรชรายการ Backup & System Restore Points แล้ว");
    }

    private async void BtnCreateRp_Click(object sender, RoutedEventArgs e)
    {
        BtnCreateRp.IsEnabled = false;
        TxtRpNote.Text = "กำลังสร้าง System Restore Point...";
        var (ok, msg) = await _backupMgr.CreateRestorePointAsync($"KingPaswel Backup {DateTime.Now:yyyy-MM-dd HH:mm}");
        TxtRpNote.Text = msg;
        LogMessage?.Invoke(msg);
        if (ok) await RefreshBackupTabAsync();
        BtnCreateRp.IsEnabled = true;
    }

    private async void BtnDeleteOldRp_Click(object sender, RoutedEventArgs e)
    {
        if (_restorePoints.Count <= 1)
        {
            TxtRpNote.Text = "มี Restore Point ไม่เกิน 1 จุด ไม่มีจุดเก่าให้ลบ";
            return;
        }
        if (MessageBox.Show($"ต้องการลบ Restore Point เก่าจำนวน {_restorePoints.Count - 1} จุด (เก็บจุดล่าสุดไว้) เพื่อคืนพื้นที่ไดรฟ์ C: หรือไม่?",
                "ยืนยันการลบ", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            return;

        BtnDeleteOldRp.IsEnabled = false;
        var (_, _, msg) = await _backupMgr.DeleteOldRestorePointsKeepLatestAsync(_restorePoints.ToList());
        TxtRpNote.Text = msg;
        LogMessage?.Invoke(msg);
        await RefreshBackupTabAsync();
        BtnDeleteOldRp.IsEnabled = true;
    }

    private async void BtnDeleteSingleRp_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button b || b.Tag is not uint seq) return;
        if (MessageBox.Show($"ต้องการลบ System Restore Point #{seq} เพื่อคืนพื้นที่ไดรฟ์ C: หรือไม่?",
                "ยืนยันการลบ", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            return;

        var btn = sender as Button;
        if (btn != null) btn.IsEnabled = false;
        try
        {
            var (_, msg) = await _backupMgr.DeleteRestorePointAsync(seq);
            TxtRpNote.Text = msg;
            LogMessage?.Invoke(msg);
            await RefreshBackupTabAsync();
        }
        finally
        {
            if (btn != null) btn.IsEnabled = true;
        }
    }

    private void BtnOpenRstrui_Click(object sender, RoutedEventArgs e)
    {
        var (_, msg) = _backupMgr.OpenSystemRestoreWizard();
        LogMessage?.Invoke(msg);
    }

    private void BtnSaveSnapshot_Click(object sender, RoutedEventArgs e)
    {
        var (_, msg) = _backupMgr.SaveSnapshotCopy();
        TxtBackupStatus.Text = msg;
        LogMessage?.Invoke(msg);
        RefreshBackupJsonAndSnapshots();
    }

    private void BtnRestoreAllJson_Click(object sender, RoutedEventArgs e)
    {
        if (_backupRecords.Count == 0)
        {
            TxtBackupStatus.Text = "ไม่มีรายการใน backup.json ให้กู้คืน";
            return;
        }
        if (MessageBox.Show($"ต้องการกู้คืนค่า Registry ทั้งหมด {_backupRecords.Count} รายการจาก backup.json หรือไม่?",
                "ยืนยันการกู้คืน", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;

        var (_, _, msg) = _backupMgr.RestoreAllEntries();
        TxtBackupStatus.Text = msg;
        LogMessage?.Invoke(msg);
        RefreshBackupJsonAndSnapshots();
        BackupsChanged?.Invoke();
    }

    private void BtnOpenBackupDir_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            _backupMgr.OpenBackupFolder();
            LogMessage?.Invoke("เปิดโฟลเดอร์ Backup เรียบร้อยแล้ว");
        }
        catch (Exception ex)
        {
            LogMessage?.Invoke($"เปิดโฟลเดอร์ Backup ไม่สำเร็จ: {ex.Message}");
        }
    }

    private void BtnRestoreEntry_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button b || b.Tag is not BackupRecordItem item) return;
        var (_, msg) = _backupMgr.RestoreEntry(item);
        TxtBackupStatus.Text = msg;
        LogMessage?.Invoke(msg);
        BackupsChanged?.Invoke();
    }

    private void BtnDeleteEntry_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button b || b.Tag is not string key) return;
        var (_, msg) = _backupMgr.DeleteEntry(key);
        TxtBackupStatus.Text = msg;
        LogMessage?.Invoke(msg);
        RefreshBackupJsonAndSnapshots();
        BackupsChanged?.Invoke();
    }

    private void BtnLoadSnapshot_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button b || b.Tag is not string path) return;
        var (_, msg) = _backupMgr.LoadSnapshotIntoActive(path);
        TxtBackupStatus.Text = msg;
        LogMessage?.Invoke(msg);
        RefreshBackupJsonAndSnapshots();
        BackupsChanged?.Invoke();
    }

    private void BtnDeleteSnapshot_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button b || b.Tag is not string path) return;
        var (_, msg) = _backupMgr.DeleteSnapshot(path);
        TxtBackupStatus.Text = msg;
        LogMessage?.Invoke(msg);
        RefreshBackupJsonAndSnapshots();
    }

    // === TAB 3: BEFORE / AFTER QUICK BENCHMARK ===

    public void RefreshBenchmarkUI()
    {
        var b = _bench.Store.Before;
        var a = _bench.Store.After;

        TxtRamBefore.Text = b != null ? $"{b.FreeRamMb:N0}" : "—";
        TxtRamAfter.Text = a != null ? $"{a.FreeRamMb:N0}" : "—";
        SetDelta(TxtRamDelta, b != null && a != null ? a.FreeRamMb - b.FreeRamMb : (double?)null, " MB", higherIsBetter: true);

        TxtTimerBefore.Text = b != null ? $"{b.TimerJitterMs:0.00}" : "—";
        TxtTimerAfter.Text = a != null ? $"{a.TimerJitterMs:0.00}" : "—";
        SetDelta(TxtTimerDelta, b != null && a != null ? Math.Round(a.TimerJitterMs - b.TimerJitterMs, 2) : (double?)null, " ms", higherIsBetter: false);
        if (a != null || b != null)
        {
            var refSnap = a ?? b!;
            TxtTimerAvgNote.Text = $"คาบเฉลี่ยจริง {refSnap.TimerAvgMs:0.00} ms · ยิ่งต่ำยิ่งนิ่ง";
        }

        TxtPingBefore.Text = b != null ? (b.DnsReachable ? $"{b.DnsPingMs:0.0}" : "N/A") : "—";
        TxtPingAfter.Text = a != null ? (a.DnsReachable ? $"{a.DnsPingMs:0.0}" : "N/A") : "—";
        SetDelta(TxtPingDelta, b != null && a != null && b.DnsReachable && a.DnsReachable ? Math.Round(a.DnsPingMs - b.DnsPingMs, 1) : (double?)null, " ms", higherIsBetter: false);

        TxtProcBefore.Text = b != null ? $"{b.BackgroundProcs}" : "—";
        TxtProcAfter.Text = a != null ? $"{a.BackgroundProcs}" : "—";
        SetDelta(TxtProcDelta, b != null && a != null ? a.BackgroundProcs - b.BackgroundProcs : (double?)null, "", higherIsBetter: false);

        TxtBenchTimes.Text = $"Before: {(b != null ? b.Timestamp : "ยังไม่ได้บันทึก")}  ·  After: {(a != null ? a.Timestamp : "ยังไม่ได้บันทึก")}";

        if (b == null)
            TxtBenchVerdict.Text = "กด '▶ รัน Quick Benchmark' ครั้งแรกเพื่อบันทึกค่า Before จากนั้นปรับทวีคแล้วกดรันอีกครั้งเพื่อเทียบผล After";
        else if (a == null)
            TxtBenchVerdict.Text = "บันทึกค่า Before เรียบร้อยแล้ว! ลองปรับทวีคหรือกด QUICK BOOST แล้วรันอีกครั้งเพื่อดูผลต่าง After";
        else
            TxtBenchVerdict.Text = $"ผลเทียบ: RAM ว่าง {(a.FreeRamMb - b.FreeRamMb):+#,0;-#,0;0} MB · Timer Jitter {(a.TimerJitterMs - b.TimerJitterMs):+0.00;-0.00;0.00} ms · DNS Ping {(a.DnsPingMs - b.DnsPingMs):+0.0;-0.0;0.0} ms · โปรเซส {(a.BackgroundProcs - b.BackgroundProcs):+0;-0;0}";
    }

    private static void SetDelta(TextBlock tb, double? delta, string unit, bool higherIsBetter)
    {
        if (!delta.HasValue)
        {
            tb.Text = "—";
            tb.Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(148, 163, 184));
            return;
        }
        double d = delta.Value;
        bool good = higherIsBetter ? d > 0 : d < 0;
        bool bad = higherIsBetter ? d < 0 : d > 0;
        string sign = d > 0 ? "+" : "";
        tb.Text = Math.Abs(d) < 0.001 ? $"0{unit}" : $"{sign}{d:0.##}{unit}";
        tb.Foreground = new System.Windows.Media.SolidColorBrush(
            good ? System.Windows.Media.Color.FromRgb(74, 222, 128) :
            bad ? System.Windows.Media.Color.FromRgb(248, 113, 113) :
            System.Windows.Media.Color.FromRgb(203, 213, 225));
    }

    private async void BtnBenchRun_Click(object sender, RoutedEventArgs e)
    {
        BtnBenchRun.IsEnabled = false;
        TxtBenchVerdict.Text = "กำลังวัดค่า RAM ว่าง · Timer Jitter · DNS Ping (1.1.1.1) · โปรเซสเบื้องหลัง...";
        bool asBefore = _bench.Store.Before == null;
        var snap = await _bench.RunAsync(asBefore);
        RefreshBenchmarkUI();
        LogMessage?.Invoke($"Quick Benchmark ({(asBefore ? "Before" : "After")}): RAM {snap.FreeRamMb:N0}MB · Timer Jitter {snap.TimerJitterMs:0.00}ms · Ping {snap.DnsPingMs:0.0}ms · Procs {snap.BackgroundProcs}");
        BtnBenchRun.IsEnabled = true;
    }

    private void BtnBenchPromote_Click(object sender, RoutedEventArgs e)
    {
        if (_bench.Store.After == null) return;
        _bench.PromoteAfterToBefore();
        RefreshBenchmarkUI();
        LogMessage?.Invoke("ย้ายผล After ไปเป็นค่าตั้งต้น Before เรียบร้อยแล้ว");
    }

    private void BtnBenchReset_Click(object sender, RoutedEventArgs e)
    {
        _bench.Reset();
        RefreshBenchmarkUI();
        LogMessage?.Invoke("รีเซ็ตผล Before / After Benchmark แล้ว");
    }
}
