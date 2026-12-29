using System.Collections.ObjectModel;
using System.Net.NetworkInformation;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using KingPaswel.Controls;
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

    // Live Ping & Packet Loss Monitor state
    private readonly DispatcherTimer _livePingTimer = new();
    private readonly List<PingSample> _liveSamples = new();
    private string _liveTargetHost = "1.1.1.1";
    private string _liveTargetLabel = "Cloudflare (1.1.1.1)";
    private double _spikeThresholdMs = 80.0;
    private bool _livePingRunning;
    private bool _livePingInFlight;

    public event Action<string>? LogMessage;
    public int LivePingSampleCount => _liveSamples.Count;
    public bool IsLivePingRunning => _livePingRunning;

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
        _livePingTimer.Interval = TimeSpan.FromSeconds(1);
        _livePingTimer.Tick += async (_, _) => await SampleLivePingAsync();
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
        BtnLiveClear.Content = AppSettingsService.T("ล้าง", "Clear");
        UpdateLiveToggleButton();

        RefreshPriorityVisuals();
        RefreshCoreVisuals();
        RefreshProcessStatusText(_lastDetectedCount);
    }

    public void RefreshTheme()
    {
        SwitchTab(_activeTab);
        RefreshPriorityVisuals();
        RefreshCoreVisuals();
        RefreshSpikeButtons();
        UpdateLiveToggleButton();
        LivePingChart.InvalidateVisual();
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

    // ---- Live Ping & Packet Loss Graph ----
    public void StopLivePing()
    {
        _livePingRunning = false;
        _livePingTimer.Stop();
        UpdateLiveToggleButton();
    }

    public void SeedLivePingDemoForScreenshot()
    {
        _liveSamples.Clear();
        _liveTargetLabel = "1.1.1.1 (Live Demo)";
        _liveTargetHost = "1.1.1.1";
        TxtLiveTargetBadge.Text = _liveTargetLabel;
        double[] demo = { 9, 10, 11, 9, 12, 10, 14, 11, 9, 10, 96, 12, 11, 10, 9, 11, 13, 12, 11, 10, -1, 11, 10, 12, 10, 11, 125, 18, 12, 10 };
        var now = DateTime.Now;
        for (int i = 0; i < demo.Length; i++)
        {
            double v = demo[i];
            double? t = v < 0 ? null : v;
            _liveSamples.Add(new PingSample(now.AddSeconds(i - demo.Length), t, v < 0 ? 10 : Math.Min(v, 13), t.HasValue && t.Value >= _spikeThresholdMs));
        }
        UpdateLivePingUi();
    }

    private void UpdateLiveToggleButton()
    {
        BtnLiveToggle.Content = _livePingRunning
            ? AppSettingsService.T("■ หยุดวัด", "■ Stop")
            : AppSettingsService.T("▶ เริ่มวัดสด", "▶ Start Live");
    }

    private void RefreshSpikeButtons()
    {
        BtnSpike50.Style = (Style)FindResource(Math.Abs(_spikeThresholdMs - 50) < 1 ? "PrimaryAmberButton" : "DarkGlassButton");
        BtnSpike80.Style = (Style)FindResource(Math.Abs(_spikeThresholdMs - 80) < 1 ? "PrimaryAmberButton" : "DarkGlassButton");
        BtnSpike120.Style = (Style)FindResource(Math.Abs(_spikeThresholdMs - 120) < 1 ? "PrimaryAmberButton" : "DarkGlassButton");
    }

    private void BtnMonitorServer_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not ServerPingEntry entry) return;
        string host = FiveMExtrasService.ExtractHost(entry.Address);
        if (string.IsNullOrWhiteSpace(host)) return;
        _liveTargetHost = host;
        _liveTargetLabel = $"{entry.Name} ({host})";
        TxtLiveTargetBadge.Text = _liveTargetLabel;
        _liveSamples.Clear();
        UpdateLivePingUi();
        if (!_livePingRunning)
        {
            _livePingRunning = true;
            _livePingTimer.Start();
            UpdateLiveToggleButton();
        }
        _ = SampleLivePingAsync();
        LogMessage?.Invoke($"Live Ping Monitor: เริ่มติดตาม {_liveTargetLabel}");
    }

    private void BtnLiveToggle_Click(object sender, RoutedEventArgs e)
    {
        if (_livePingRunning)
        {
            StopLivePing();
            LogMessage?.Invoke("Live Ping Monitor: หยุดการวัดต่อเนื่องแล้ว");
        }
        else
        {
            _livePingRunning = true;
            TxtLiveTargetBadge.Text = _liveTargetLabel;
            _livePingTimer.Start();
            UpdateLiveToggleButton();
            _ = SampleLivePingAsync();
            LogMessage?.Invoke($"Live Ping Monitor: เริ่มวัดสด {_liveTargetLabel} (เกณฑ์ Spike {_spikeThresholdMs:0} ms)");
        }
    }

    private void BtnLiveClear_Click(object sender, RoutedEventArgs e)
    {
        _liveSamples.Clear();
        UpdateLivePingUi();
    }

    private void BtnSpikeThr_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button b && double.TryParse(b.Tag?.ToString(), out double ms))
        {
            _spikeThresholdMs = ms;
            RefreshSpikeButtons();
            for (int i = 0; i < _liveSamples.Count; i++)
            {
                var s = _liveSamples[i];
                _liveSamples[i] = s with { IsSpike = s.TargetMs.HasValue && s.TargetMs.Value >= _spikeThresholdMs };
            }
            UpdateLivePingUi();
        }
    }

    private static async Task<double?> PingOnceMsAsync(string host, int timeoutMs = 850)
    {
        try
        {
            using var p = new Ping();
            var reply = await p.SendPingAsync(host, timeoutMs);
            if (reply.Status == IPStatus.Success)
                return reply.RoundtripTime;
        }
        catch { }
        return null;
    }

    private async Task SampleLivePingAsync()
    {
        if (_livePingInFlight) return;
        _livePingInFlight = true;
        try
        {
            bool useRef = !_liveTargetHost.Equals("1.1.1.1", StringComparison.OrdinalIgnoreCase);
            var tTask = PingOnceMsAsync(_liveTargetHost);
            var rTask = useRef ? PingOnceMsAsync("1.1.1.1") : Task.FromResult<double?>(null);
            await Task.WhenAll(tTask, rTask);

            double? tMs = tTask.Result;
            double? rMs = rTask.Result;
            bool isSpike = tMs.HasValue && tMs.Value >= _spikeThresholdMs;
            _liveSamples.Add(new PingSample(DateTime.Now, tMs, rMs, isSpike));
            if (_liveSamples.Count > 60) _liveSamples.RemoveAt(0);
            UpdateLivePingUi();
        }
        finally
        {
            _livePingInFlight = false;
        }
    }

    private void UpdateLivePingUi()
    {
        bool showRef = !_liveTargetHost.Equals("1.1.1.1", StringComparison.OrdinalIgnoreCase);
        LivePingChart.UpdateSamples(_liveSamples, _spikeThresholdMs, showRef);

        if (_liveSamples.Count == 0)
        {
            TxtLiveCur.Text = "—";
            TxtLiveAvg.Text = "—";
            TxtLiveJit.Text = "—";
            TxtLiveLoss.Text = "0%";
            TxtLiveSpikes.Text = "0";
            TxtLiveVerdict.Text = AppSettingsService.T(
                "เลือกเซิร์ฟแล้วกด 'เริ่มวัดสด' เพื่อเทียบกราฟ Ping กับ 1.1.1.1 แบบเรียลไทม์",
                "Select a server and click 'Start Live' to monitor Ping vs 1.1.1.1");
            return;
        }

        var last = _liveSamples[^1];
        TxtLiveCur.Text = last.TargetMs.HasValue ? $"{last.TargetMs.Value:0} ms" : "LOSS";
        TxtLiveCur.Foreground = new SolidColorBrush(last.TargetMs.HasValue
            ? (last.IsSpike ? Color.FromRgb(251, 191, 36) : Color.FromRgb(255, 255, 255))
            : Color.FromRgb(248, 113, 113));

        var valid = _liveSamples.Where(s => s.TargetMs.HasValue).Select(s => s.TargetMs!.Value).ToList();
        int lossCnt = _liveSamples.Count - valid.Count;
        double lossPct = lossCnt * 100.0 / _liveSamples.Count;
        int spikeCnt = _liveSamples.Count(s => s.IsSpike);

        TxtLiveAvg.Text = valid.Count > 0 ? $"{valid.Average():0.0} ms" : "—";
        double jitter = 0;
        if (valid.Count >= 2)
        {
            double sumDiff = 0;
            for (int i = 1; i < valid.Count; i++) sumDiff += Math.Abs(valid[i] - valid[i - 1]);
            jitter = sumDiff / (valid.Count - 1);
        }
        TxtLiveJit.Text = valid.Count >= 2 ? $"{jitter:0.0} ms" : "—";
        TxtLiveLoss.Text = $"{lossPct:0.#}%";
        TxtLiveLoss.Foreground = new SolidColorBrush(lossPct >= 5 ? Color.FromRgb(248, 113, 113) : lossPct > 0 ? Color.FromRgb(251, 191, 36) : Color.FromRgb(74, 222, 128));
        TxtLiveSpikes.Text = spikeCnt.ToString();

        // Smart Verdict: Local ISP/Wi-Fi vs Game Server
        if (showRef)
        {
            var refValid = _liveSamples.Where(s => s.RefMs.HasValue).Select(s => s.RefMs!.Value).ToList();
            double refAvg = refValid.Count > 0 ? refValid.Average() : 0;
            int refLoss = _liveSamples.Count(s => !s.RefMs.HasValue);
            bool targetBad = lossPct >= 3 || spikeCnt >= 2 || (valid.Count > 0 && valid.Average() >= _spikeThresholdMs);
            bool refBad = refLoss >= 2 || refAvg >= _spikeThresholdMs * 0.85;

            if (!targetBad)
                TxtLiveVerdict.Text = AppSettingsService.T("✓ เชื่อมต่อเสถียร (ทั้งเซิร์ฟเวอร์และเน็ต 1.1.1.1 ปกติ)", "✓ Stable connection (both server and 1.1.1.1 look good)");
            else if (refBad)
                TxtLiveVerdict.Text = AppSettingsService.T("⚠ เน็ตบ้าน / Wi-Fi / ISP มีอาการกระตุก (1.1.1.1 แกว่งพร้อมกัน)", "⚠ Local Wi-Fi / ISP lag detected (1.1.1.1 spiked too)");
            else
                TxtLiveVerdict.Text = AppSettingsService.T("⚠ เซิร์ฟเวอร์เกมหรือเส้นทางเน็ตหน่วง (เน็ตหลัก 1.1.1.1 ปกติดี)", "⚠ Game server / routing issue (your 1.1.1.1 internet is fine)");
        }
        else
        {
            bool bad = lossPct >= 3 || spikeCnt >= 2;
            TxtLiveVerdict.Text = bad
                ? AppSettingsService.T("⚠ พบ Lag Spike / Packet Loss บนเน็ตหลัก (1.1.1.1)", "⚠ Lag spikes or packet loss detected on 1.1.1.1")
                : AppSettingsService.T("✓ เน็ตหลัก (1.1.1.1) เสถียรดี ไม่มี Packet Loss สูง", "✓ Core internet (1.1.1.1) looks stable");
        }
    }
}
