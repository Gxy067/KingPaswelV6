using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using KingPaswel.Services;

namespace KingPaswel.Views;

public partial class FiveMManagerView : UserControl
{
    private readonly FiveMManagerService _svc;
    private readonly FiveMExtrasService _extras = new();
    private readonly List<Button> _prioButtons = new();
    private readonly List<(int coreIdx, Button btn)> _coreButtons = new();
    private readonly ObservableCollection<FiveMCacheItem> _cacheItems = new();
    private readonly ObservableCollection<ServerPingEntry> _servers = new();

    private string _selectedPriority;
    private long _selectedMask;
    private int _lastDetectedCount;
    private int _activeTab; // 0 = Affinity, 1 = Cache & Graphics, 2 = Server Ping

    public event Action<string>? LogMessage;

    public int CoreButtonCount => _coreButtons.Count;
    public int DetectedProcessCount => _lastDetectedCount;
    public int CacheCategoryCount => _cacheItems.Count;
    public int ServerEntryCount => _servers.Count;
    public string SelectedPriority => _selectedPriority;
    public long SelectedAffinityMask => _selectedMask;

    public FiveMManagerView(FiveMManagerService svc)
    {
        InitializeComponent();
        _svc = svc;

        var cfg = AppSettingsService.Current;
        _selectedPriority = string.IsNullOrWhiteSpace(cfg.FiveMPriority) ? "High" : cfg.FiveMPriority;
        _selectedMask = cfg.FiveMAffinityMask == 0 ? _svc.AllCoresMask : _svc.NormalizeMask(cfg.FiveMAffinityMask);
        TglAutoApply.IsChecked = cfg.FiveMAutoApply;
        ChkIncludeSub.IsChecked = cfg.FiveMIncludeSubProcs;

        // Init Cache items
        foreach (var ci in _extras.CreateCacheItems()) _cacheItems.Add(ci);
        CacheList.ItemsSource = _cacheItems;
        TxtCachePath.Text = _extras.IsFiveMInstalled
            ? _extras.FiveMDataPath
            : $"{_extras.FiveMDataPath}  (ยังไม่พบการติดตั้ง FiveM)";
        TxtGfxPath.Text = _extras.HasOriginalBackup
            ? $"{_extras.SettingsXmlPath}  (มี Backup แล้ว)"
            : _extras.SettingsXmlPath;

        // Init Saved Servers
        foreach (var s in cfg.SavedServers)
            _servers.Add(new ServerPingEntry { Name = s.Name, Address = s.Address });
        ServerList.ItemsSource = _servers;

        BuildPriorityButtons();
        BuildCoreButtons();
        ApplyLanguage();
        RefreshAll();
    }

    public void SwitchTab(int index)
    {
        _activeTab = index;
        PanelAffinity.Visibility = index == 0 ? Visibility.Visible : Visibility.Collapsed;
        PanelCacheGfx.Visibility = index == 1 ? Visibility.Visible : Visibility.Collapsed;
        PanelServerPing.Visibility = index == 2 ? Visibility.Visible : Visibility.Collapsed;

        TabAffinity.Style = (Style)FindResource(index == 0 ? "PrimaryAmberButton" : "DarkGlassButton");
        TabCacheGfx.Style = (Style)FindResource(index == 1 ? "PrimaryAmberButton" : "DarkGlassButton");
        TabServerPing.Style = (Style)FindResource(index == 2 ? "PrimaryAmberButton" : "DarkGlassButton");

        if (index == 1)
            _ = _extras.ScanCachesAsync(_cacheItems);
    }

    public void ApplyLanguage()
    {
        TxtTitle.Text = AppSettingsService.T("FiveM Manager", "FiveM Manager");
        TxtAutoLabel.Text = AppSettingsService.T("ตั้งอัตโนมัติ", "Auto-Apply");
        BtnRefresh.Content = AppSettingsService.T("สแกน FiveM", "Scan FiveM");
        TabAffinity.Content = AppSettingsService.T("Affinity & Priority", "Affinity & Priority");
        TabCacheGfx.Content = AppSettingsService.T("ล้างแคช & กราฟิก", "Cache & Graphics");
        TabServerPing.Content = AppSettingsService.T("เช็ก Ping เซิร์ฟ", "Server Ping");

        TxtPrioHdr.Text = AppSettingsService.T("ลำดับความสำคัญ CPU", "CPU PRIORITY");
        TxtPrioSub.Text = AppSettingsService.T("เลือกลำดับความสำคัญ CPU ให้ FiveM (แนะนำ High)", "Select CPU scheduling priority for FiveM (High recommended)");
        TxtRtWarn.Text = AppSettingsService.T("⚠ RealTime อาจทำให้เมาส์/คีย์บอร์ดกระตุก แนะนำ High แทน", "⚠ RealTime can starve mouse/keyboard input. High is recommended.");
        ChkIncludeSub.Content = AppSettingsService.T("ปรับรวม SubProcess / ChromeBrowser ด้วย", "Also apply to SubProcess / ChromeBrowser");
        TxtAffHdr.Text = AppSettingsService.T("จัดการคอร์ CPU (AFFINITY)", "CPU AFFINITY MANAGER");
        TxtAffSub.Text = AppSettingsService.T($"เลือกคอร์/เธรด CPU ที่ให้ FiveM ทำงาน ({_svc.CoreCount} threads)", $"Choose which CPU cores/threads FiveM may use ({_svc.CoreCount} threads)");
        BtnApplyLive.Content = AppSettingsService.T("ใช้งานกับ FiveM ทันที", "Apply to Running FiveM");
        BtnSaveReg.Content = AppSettingsService.T("บันทึกถาวร (Registry IFEO)", "Save Persistent Priority (IFEO)");
        BtnClearReg.Content = AppSettingsService.T("คืนค่า Priority เริ่มต้น", "Restore Default Priority");

        BtnScanCache.Content = AppSettingsService.T("สแกนแคช", "Scan Cache");
        BtnCleanCache.Content = AppSettingsService.T("ล้างแคชที่เลือก", "Clean Selected");
        BtnRestoreGfx.Content = AppSettingsService.T("คืนค่าไฟล์เดิม (Backup)", "Restore Original");

        RefreshPriorityVisuals();
        RefreshCoreVisuals();
        RefreshProcessStatusText(_lastDetectedCount);
    }

    public void RefreshTheme()
    {
        SwitchTab(_activeTab);
        RefreshPriorityVisuals();
        RefreshCoreVisuals();
    }

    public void RefreshAll()
    {
        var procs = _svc.ScanProcesses();
        _lastDetectedCount = procs.Count;
        ProcList.ItemsSource = procs;
        RefreshProcessStatusText(procs.Count);

        string? regPrio = _svc.ReadPersistentPriority();
        TxtRegState.Text = string.IsNullOrEmpty(regPrio) ? "IFEO: Default" : $"IFEO: {regPrio}";
        TxtMaskSummary.Text = _svc.FormatMaskSummary(_selectedMask);
    }

    private void RefreshProcessStatusText(int count)
    {
        bool running = count > 0;
        DotStatus.Fill = new SolidColorBrush(running ? Color.FromRgb(34, 197, 94) : Color.FromRgb(107, 114, 128));
        TxtProcStatus.Text = running
            ? AppSettingsService.T($"ตรวจพบโปรเซส FiveM กำลังทำงาน ({count} โปรเซส)", $"FiveM detected running ({count} process{(count > 1 ? "es" : "")})")
            : AppSettingsService.T("ไม่พบ FiveM ที่กำลังเปิดอยู่", "No running FiveM process detected");
    }

    private void TabAffinity_Click(object sender, RoutedEventArgs e) => SwitchTab(0);
    private void TabCacheGfx_Click(object sender, RoutedEventArgs e) => SwitchTab(1);
    private void TabServerPing_Click(object sender, RoutedEventArgs e) => SwitchTab(2);

    // ---- Affinity & Priority ----
    private void BuildPriorityButtons()
    {
        PriorityGrid.Children.Clear();
        _prioButtons.Clear();
        foreach (var opt in FiveMManagerService.PriorityOptions)
        {
            var btn = new Button
            {
                Content = opt.Label,
                Tag = opt.Key,
                Margin = new Thickness(0, 0, 7, 7),
                Padding = new Thickness(10, 9, 10, 9),
                FontSize = 11.5,
                Style = (Style)FindResource("DarkGlassButton")
            };
            btn.Click += (_, _) => SelectPriority(opt.Key);
            PriorityGrid.Children.Add(btn);
            _prioButtons.Add(btn);
        }
        RefreshPriorityVisuals();
    }

    public void SelectPriority(string key)
    {
        _selectedPriority = key;
        AppSettingsService.Current.FiveMPriority = key;
        AppSettingsService.Save();
        RefreshPriorityVisuals();
    }

    private void RefreshPriorityVisuals()
    {
        foreach (var btn in _prioButtons)
        {
            bool active = string.Equals(btn.Tag as string, _selectedPriority, StringComparison.OrdinalIgnoreCase);
            btn.Style = (Style)FindResource(active ? "PrimaryAmberButton" : "DarkGlassButton");
        }
        RealTimeWarning.Visibility = _selectedPriority.Equals("RealTime", StringComparison.OrdinalIgnoreCase)
            ? Visibility.Visible : Visibility.Collapsed;
    }

    private void BuildCoreButtons()
    {
        CoreGrid.Children.Clear();
        _coreButtons.Clear();
        for (int i = 0; i < _svc.CoreCount; i++)
        {
            int idx = i;
            var btn = new Button
            {
                Content = $"CPU {idx}",
                Width = 68,
                Height = 34,
                Margin = new Thickness(0, 0, 6, 6),
                Padding = new Thickness(6, 4, 6, 4),
                FontSize = 11,
                FontFamily = (FontFamily)FindResource("MonoFont"),
                Style = (Style)FindResource("DarkGlassButton")
            };
            btn.Click += (_, _) => ToggleCore(idx);
            CoreGrid.Children.Add(btn);
            _coreButtons.Add((idx, btn));
        }
        RefreshCoreVisuals();
    }

    private void ToggleCore(int idx)
    {
        long next = _selectedMask ^ (1L << idx);
        if ((next & _svc.AllCoresMask) == 0)
        {
            TxtActionFeedback.Text = AppSettingsService.T("ต้องเลือกอย่างน้อย 1 คอร์", "At least 1 CPU core must remain selected");
            return;
        }
        _selectedMask = next & _svc.AllCoresMask;
        AppSettingsService.Current.FiveMAffinityMask = _selectedMask;
        AppSettingsService.Save();
        RefreshCoreVisuals();
    }

    public void ApplyAffinityPreset(string preset)
    {
        _selectedMask = _svc.PresetMask(preset);
        AppSettingsService.Current.FiveMAffinityMask = _selectedMask;
        AppSettingsService.Save();
        RefreshCoreVisuals();
    }

    private void RefreshCoreVisuals()
    {
        foreach (var (idx, btn) in _coreButtons)
        {
            bool on = (_selectedMask & (1L << idx)) != 0;
            btn.Style = (Style)FindResource(on ? "PrimaryAmberButton" : "DarkGlassButton");
        }
        TxtMaskSummary.Text = _svc.FormatMaskSummary(_selectedMask);
    }

    private void PresetBtn_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button b && b.Tag is string preset)
            ApplyAffinityPreset(preset);
    }

    private void TglAutoApply_Click(object sender, RoutedEventArgs e)
    {
        bool on = TglAutoApply.IsChecked == true;
        AppSettingsService.Current.FiveMAutoApply = on;
        AppSettingsService.Save();
        LogMessage?.Invoke(on
            ? $"เปิด Auto-Apply FiveM (Priority={_selectedPriority}, {_svc.FormatMaskSummary(_selectedMask)})"
            : "ปิด Auto-Apply FiveM แล้ว");
    }

    private void ChkIncludeSub_Click(object sender, RoutedEventArgs e)
    {
        AppSettingsService.Current.FiveMIncludeSubProcs = ChkIncludeSub.IsChecked == true;
        AppSettingsService.Save();
    }

    private void BtnRefresh_Click(object sender, RoutedEventArgs e)
    {
        RefreshAll();
        TxtActionFeedback.Text = AppSettingsService.T(
            $"สแกนเสร็จแล้ว - พบ {_lastDetectedCount} โปรเซส FiveM",
            $"Scan complete - {_lastDetectedCount} FiveM process(es) found");
    }

    private void BtnApplyLive_Click(object sender, RoutedEventArgs e)
    {
        var (ok, fail, msgs) = _svc.ApplyLive(_selectedPriority, _selectedMask, ChkIncludeSub.IsChecked == true);
        foreach (var m in msgs) LogMessage?.Invoke(m);
        TxtActionFeedback.Text = ok > 0
            ? AppSettingsService.T($"ใช้งานสำเร็จ {ok} โปรเซส{(fail > 0 ? $" (ผิดพลาด {fail})" : "")}",
                                   $"Applied to {ok} process(es){(fail > 0 ? $" ({fail} failed)" : "")}")
            : (msgs.FirstOrDefault() ?? "");
        RefreshAll();
    }

    private void BtnSaveReg_Click(object sender, RoutedEventArgs e)
    {
        var (_, msg) = _svc.SavePersistentRegistry(_selectedPriority);
        TxtActionFeedback.Text = msg;
        LogMessage?.Invoke(msg);
        RefreshAll();
    }

    private void BtnClearReg_Click(object sender, RoutedEventArgs e)
    {
        var (_, msg) = _svc.ClearPersistentRegistry();
        TxtActionFeedback.Text = msg;
        LogMessage?.Invoke(msg);
        RefreshAll();
    }

    // ---- Cache & Graphics ----
    private async void BtnScanCache_Click(object sender, RoutedEventArgs e)
    {
        BtnScanCache.IsEnabled = false;
        BtnCleanCache.IsEnabled = false;
        TxtCacheFeedback.Text = "กำลังสแกนแคช FiveM...";
        await _extras.ScanCachesAsync(_cacheItems);
        long total = _cacheItems.Sum(i => i.SizeBytes);
        TxtCacheFeedback.Text = _extras.IsFiveMInstalled
            ? $"สแกนเสร็จแล้ว · พบแคชทั้งหมด {Models.CleanupItem.FormatBytes(total)}"
            : "ไม่พบโฟลเดอร์ FiveM บนเครื่องนี้ (%LOCALAPPDATA%\\FiveM\\FiveM.app\\data)";
        LogMessage?.Invoke($"FiveM Cache Scan: {Models.CleanupItem.FormatBytes(total)}");
        BtnScanCache.IsEnabled = true;
        BtnCleanCache.IsEnabled = true;
    }

    private async void BtnCleanCache_Click(object sender, RoutedEventArgs e)
    {
        if (!_cacheItems.Any(i => i.IsEnabled))
        {
            TxtCacheFeedback.Text = "กรุณาเลือกอย่างน้อย 1 หมวดก่อนกดล้าง";
            return;
        }
        BtnScanCache.IsEnabled = false;
        BtnCleanCache.IsEnabled = false;
        TxtCacheFeedback.Text = "กำลังล้างแคช FiveM...";
        var (freed, skipped) = await _extras.CleanCachesAsync(_cacheItems);
        await _extras.ScanCachesAsync(_cacheItems);
        string msg = $"ล้างแคช FiveM เสร็จแล้ว · ได้พื้นที่คืน {Models.CleanupItem.FormatBytes(freed)}{(skipped > 0 ? $" (ข้ามไฟล์ที่ใช้อยู่ {skipped})" : "")}";
        TxtCacheFeedback.Text = msg;
        LogMessage?.Invoke(msg);
        BtnScanCache.IsEnabled = true;
        BtnCleanCache.IsEnabled = true;
    }

    private void BtnGfxPreset_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not string id) return;
        var preset = FiveMExtrasService.GraphicsPresets.FirstOrDefault(p => p.Id == id);
        if (preset == null) return;
        var (_, msg) = _extras.ApplyGraphicsPreset(preset);
        TxtGfxFeedback.Text = msg;
        TxtGfxPath.Text = _extras.HasOriginalBackup
            ? $"{_extras.SettingsXmlPath}  (มี Backup แล้ว)"
            : _extras.SettingsXmlPath;
        LogMessage?.Invoke(msg);
    }

    private void BtnRestoreGfx_Click(object sender, RoutedEventArgs e)
    {
        var (_, msg) = _extras.RestoreGraphicsBackup();
        TxtGfxFeedback.Text = msg;
        TxtGfxPath.Text = _extras.HasOriginalBackup
            ? $"{_extras.SettingsXmlPath}  (มี Backup แล้ว)"
            : _extras.SettingsXmlPath;
        LogMessage?.Invoke(msg);
    }

    // ---- Server Ping Checker ----
    private void PersistServers()
    {
        AppSettingsService.Current.SavedServers = _servers
            .Select(s => new SavedGameServer { Name = s.Name, Address = s.Address })
            .ToList();
        AppSettingsService.Save();
    }

    private void BtnAddServer_Click(object sender, RoutedEventArgs e)
    {
        string addr = TxtSrvAddr.Text.Trim();
        if (string.IsNullOrWhiteSpace(addr))
        {
            TxtPingHint.Text = "กรุณากรอก IP หรือ Domain เซิร์ฟเวอร์";
            return;
        }
        string name = string.IsNullOrWhiteSpace(TxtSrvName.Text) ? addr : TxtSrvName.Text.Trim();
        var entry = new ServerPingEntry { Name = name, Address = addr };
        _servers.Add(entry);
        PersistServers();
        TxtSrvName.Text = "";
        TxtSrvAddr.Text = "";
        TxtPingHint.Text = $"เพิ่มเซิร์ฟเวอร์ [{name}] แล้ว";
        LogMessage?.Invoke($"เพิ่มเซิร์ฟเวอร์สำหรับเช็ก Ping: {name} ({addr})");
    }

    private void BtnRemoveServer_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is ServerPingEntry entry)
        {
            _servers.Remove(entry);
            PersistServers();
            TxtPingHint.Text = $"ลบเซิร์ฟเวอร์ [{entry.Name}] แล้ว";
            LogMessage?.Invoke($"ลบเซิร์ฟเวอร์ออกจากรายการ Ping: {entry.Name} ({entry.Address})");
        }
    }

    private async void BtnPingOne_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is ServerPingEntry entry)
        {
            btn.IsEnabled = false;
            try
            {
                await _extras.PingServerAsync(entry);
                LogMessage?.Invoke($"Server Ping [{entry.Name}]: {entry.StatusText}");
            }
            finally
            {
                btn.IsEnabled = true;
            }
        }
    }

    private async void BtnPingAll_Click(object sender, RoutedEventArgs e)
    {
        if (_servers.Count == 0)
        {
            TxtPingHint.Text = "ยังไม่มีเซิร์ฟเวอร์ในรายการ — เพิ่ม IP หรือ Domain ก่อนกดเช็ก";
            return;
        }
        BtnPingAll.IsEnabled = false;
        try
        {
            TxtPingHint.Text = $"กำลังเช็ก Ping {_servers.Count} เซิร์ฟเวอร์...";
            await Task.WhenAll(_servers.Select(s => _extras.PingServerAsync(s)));
            TxtPingHint.Text = $"เช็ก Ping ครบ {_servers.Count} เซิร์ฟเวอร์แล้ว";
            LogMessage?.Invoke($"เช็ก Ping ครบ {_servers.Count} เซิร์ฟเวอร์แล้ว");
        }
        finally
        {
            BtnPingAll.IsEnabled = true;
        }
    }
}
