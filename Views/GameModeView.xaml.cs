using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using KingPaswel.Services;

namespace KingPaswel.Views;

public partial class GameModeView : UserControl
{
    private readonly ProcessKillerService _killer;
    private readonly DriverLatencyService _drivers = new();
    private readonly ObservableCollection<GameProfileRule> _rules = new();
    private readonly ObservableCollection<BgProcessGroupItem> _bgItems = new();
    private readonly ObservableCollection<DriverAuditItem> _driverItems = new();

    private string _activeTab = "profiles";
    private bool _driversLoadedOnce;
    private bool _initializing = true;

    public event Action<string>? LogMessage;

    public string ActiveTab => _activeTab;
    public int ProfileCount => _rules.Count;
    public int BackgroundAppCount => _bgItems.Count;
    public int DriverCount => _driverItems.Count;

    public GameModeView(ProcessKillerService killer)
    {
        InitializeComponent();
        _killer = killer;

        if (AppSettingsService.Current.GameProfiles == null || AppSettingsService.Current.GameProfiles.Count == 0)
            AppSettingsService.Current.GameProfiles = GameProfileService.CreateDefaultRules();

        foreach (var r in AppSettingsService.Current.GameProfiles) _rules.Add(r);
        ProfilesList.ItemsSource = _rules;
        KillerList.ItemsSource = _bgItems;
        DriversList.ItemsSource = _driverItems;

        TglProfilesMaster.IsChecked = AppSettingsService.Current.PerGameProfilesEnabled;
        RefreshDriverSwitches();
        ApplyLanguage();
        _initializing = false;
    }

    public void EnsureLoaded()
    {
        if (_activeTab == "killer" && _bgItems.Count == 0)
            RefreshBackgroundApps();
        else if (_activeTab == "drivers" && !_driversLoadedOnce)
            _ = ScanDriversAsync();
    }

    public void ApplyLanguage()
    {
        TxtEyebrow.Text = AppSettingsService.T("เอนจินเกม // โปรไฟล์อัตโนมัติ", "GAMING ENGINE // AUTO PROFILES");
        TxtTitle.Text = AppSettingsService.T("Game Mode & ความหน่วง", "Game Mode & Latency");
        TabBtnProfiles.Content = AppSettingsService.T("โปรไฟล์แยกเกม", "Per-Game Profiles");
        TabBtnKiller.Content = AppSettingsService.T("ปิดโปรเซสกินแรม", "Process Killer");
        TabBtnDrivers.Content = AppSettingsService.T("ไดรเวอร์ & USB/Audio", "Drivers & USB/Audio");
        TxtProfMasterTitle.Text = AppSettingsService.T("เปิดใช้ Per-Game Auto Profile Switcher", "Enable Per-Game Auto Profile Switcher");
        TxtProfMasterSub.Text = AppSettingsService.T(
            "เปิดเกม → ตั้ง Priority / Affinity / 0.5ms / Power Plan / ปิดแอพเบื้องหลัง · ปิดเกม → คืนค่าเดิมอัตโนมัติ",
            "On launch → Priority / No Core 0 / 0.5ms / HighPerf Plan / Kill BG · On exit → Auto-restore");
        BtnAddRule.Content = AppSettingsService.T("+ เพิ่มเกม", "+ Add Game");
        BtnScanBg.Content = AppSettingsService.T("สแกนใหม่", "Rescan");
        BtnRelaunchBg.Content = $"{AppSettingsService.T("เปิดกลับ", "Relaunch")} ({_killer.LastKilledCount})";
        BtnKillSelected.Content = AppSettingsService.T("ปิดที่เลือก", "Kill Selected");
        TxtUsbSuspendHdr.Text = AppSettingsService.T("ปิด USB Selective Suspend", "Disable USB Selective Suspend");
        TxtUsbSuspendSub.Text = AppSettingsService.T("ลดอาการเมาส์หลุด / คีย์บอร์ดหน่วง / หูฟังตัดตอนเล่นเกม", "Prevents mouse/keyboard/headset disconnects during play");
        TxtAudioLatHdr.Text = AppSettingsService.T("Audio Low-Latency (MMCSS)", "Audio Low-Latency (MMCSS)");
        TxtAudioLatSub.Text = AppSettingsService.T("เพิ่ม Priority ให้เธรดเสียง ลดอาการเสียงแตก/กระตุก", "Prioritizes audio threads to cut crackling/stutter");
        TxtPollHdr.Text = AppSettingsService.T("USB / Mouse Polling Rate Tester (เลื่อนเมาส์วนในกรอบนี้)", "USB / Mouse Polling Rate Tester (Move mouse inside)");
        TxtDriverListHdr.Text = AppSettingsService.T("ไดรเวอร์หลัก (GPU / LAN / Audio / USB)", "Key Drivers (GPU / LAN / Audio / USB)");
        BtnScanDrivers.Content = AppSettingsService.T("สแกนไดรเวอร์", "Scan Drivers");
    }

    public void RefreshTheme() => SwitchTab(_activeTab);

    public void SwitchTab(string tab)
    {
        _activeTab = tab;
        PanelProfiles.Visibility = tab == "profiles" ? Visibility.Visible : Visibility.Collapsed;
        PanelKiller.Visibility = tab == "killer" ? Visibility.Visible : Visibility.Collapsed;
        PanelDrivers.Visibility = tab == "drivers" ? Visibility.Visible : Visibility.Collapsed;

        TabBtnProfiles.Style = (Style)FindResource(tab == "profiles" ? "PrimaryAmberButton" : "DarkGlassButton");
        TabBtnKiller.Style = (Style)FindResource(tab == "killer" ? "PrimaryAmberButton" : "DarkGlassButton");
        TabBtnDrivers.Style = (Style)FindResource(tab == "drivers" ? "PrimaryAmberButton" : "DarkGlassButton");

        if (tab == "killer" && _bgItems.Count == 0) RefreshBackgroundApps();
        if (tab == "drivers" && !_driversLoadedOnce) _ = ScanDriversAsync();
    }

    public void SetActiveGameSession(string? gameName)
    {
        bool active = !string.IsNullOrWhiteSpace(gameName);
        DotActiveGame.Fill = new SolidColorBrush(active ? Color.FromRgb(74, 222, 128) : Color.FromRgb(107, 114, 128));
        TxtActiveSession.Text = active
            ? AppSettingsService.T($"กำลังใช้งานโปรไฟล์: {gameName}", $"Active Profile: {gameName}")
            : AppSettingsService.T("พร้อมตรวจจับเกมอัตโนมัติ", "Idle — Watching enabled profiles");
    }

    private void SaveRules()
    {
        AppSettingsService.Current.GameProfiles = _rules.ToList();
        AppSettingsService.Save();
    }

    private void TabBtn_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button b && b.Tag is string tab) SwitchTab(tab);
    }

    private void TglProfilesMaster_Click(object sender, RoutedEventArgs e)
    {
        if (_initializing) return;
        bool on = TglProfilesMaster.IsChecked == true;
        AppSettingsService.Current.PerGameProfilesEnabled = on;
        AppSettingsService.Save();
        LogMessage?.Invoke(on ? "เปิด Per-Game Auto Profile Switcher แล้ว" : "ปิด Per-Game Auto Profile Switcher แล้ว");
    }

    private void RuleOption_Changed(object sender, RoutedEventArgs e)
    {
        if (_initializing) return;
        SaveRules();
        ProfilesList.Items.Refresh();
    }

    private void BtnAddRule_Click(object sender, RoutedEventArgs e)
    {
        string name = TxtNewGameName.Text.Trim();
        string proc = TxtNewGameProc.Text.Trim();
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(proc))
        {
            LogMessage?.Invoke("กรุณากรอกชื่อเกมและชื่อโปรเซส (เช่น r5apex)");
            return;
        }
        var rule = new GameProfileRule { DisplayName = name, ProcessNames = proc };
        _rules.Add(rule);
        SaveRules();
        TxtNewGameName.Text = "";
        TxtNewGameProc.Text = "";
        LogMessage?.Invoke($"เพิ่มโปรไฟล์เกม [{name}] ({proc}) แล้ว");
    }

    private void BtnRemoveRule_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button b || b.Tag is not GameProfileRule rule) return;
        _rules.Remove(rule);
        SaveRules();
        LogMessage?.Invoke($"ลบโปรไฟล์เกม [{rule.DisplayName}] แล้ว");
    }

    // ---- Tab 2: Process Killer ----
    public void RefreshBackgroundApps()
    {
        var items = _killer.ScanBackgroundApps(preselectDefault: true);
        _bgItems.Clear();
        foreach (var it in items) _bgItems.Add(it);
        long totalRam = _bgItems.Sum(i => i.RamMb);
        TxtKillerSummary.Text = AppSettingsService.T(
            $"พบแอพเบื้องหลัง {_bgItems.Count} รายการ · ใช้ RAM รวม {totalRam:N0} MB",
            $"Found {_bgItems.Count} background app(s) · {totalRam:N0} MB total RAM");
        BtnRelaunchBg.Content = $"{AppSettingsService.T("เปิดกลับ", "Relaunch")} ({_killer.LastKilledCount})";
    }

    private void BtnScanBg_Click(object sender, RoutedEventArgs e)
    {
        RefreshBackgroundApps();
        LogMessage?.Invoke($"Process Killer: สแกนพบ {_bgItems.Count} แอพเบื้องหลัง");
    }

    private void BtnKillSelected_Click(object sender, RoutedEventArgs e)
    {
        var selected = _bgItems.Where(i => i.IsSelected).ToList();
        if (selected.Count == 0)
        {
            TxtKillerStatus.Text = AppSettingsService.T("ยังไม่ได้เลือกแอพที่ต้องการปิด", "No background apps selected");
            return;
        }
        if (MessageBox.Show(
                AppSettingsService.T(
                    $"ต้องการปิดแอพที่เลือกจำนวน {selected.Count} รายการเพื่อคืนแรมก่อนเล่นเกมหรือไม่?",
                    $"Close {selected.Count} selected background app(s) before gaming?"),
                AppSettingsService.T("ยืนยันการปิดแอพเบื้องหลัง", "Confirm Close Apps"),
                MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;

        var (killed, freedMb, logs) = _killer.KillSelected(selected);
        foreach (var l in logs) LogMessage?.Invoke(l);
        TxtKillerStatus.Text = AppSettingsService.T(
            $"ปิดสำเร็จ {killed} รายการ · คืนแรมประมาณ {freedMb:N0} MB (กด 'เปิดกลับ' ได้หลังเล่นเกม)",
            $"Closed {killed} app(s) · Freed ~{freedMb:N0} MB (click 'Relaunch' after gaming)");
        RefreshBackgroundApps();
    }

    private void BtnRelaunchBg_Click(object sender, RoutedEventArgs e)
    {
        if (_killer.LastKilledCount == 0)
        {
            TxtKillerStatus.Text = AppSettingsService.T("ไม่มีแอพที่ถูกปิดไว้ให้เปิดกลับ", "No closed apps queued for relaunch");
            return;
        }
        var (ok, logs) = _killer.RelaunchLastKilled();
        foreach (var l in logs) LogMessage?.Invoke(l);
        TxtKillerStatus.Text = AppSettingsService.T($"เปิดกลับเรียบร้อย {ok} รายการ", $"Relaunched {ok} app(s)");
        BtnRelaunchBg.Content = $"{AppSettingsService.T("เปิดกลับ", "Relaunch")} ({_killer.LastKilledCount})";
    }

    // ---- Tab 3: Drivers & USB / Audio ----
    private void RefreshDriverSwitches()
    {
        TglUsbSuspend.IsChecked = _drivers.IsUsbSelectiveSuspendDisabled();
        TglAudioLat.IsChecked = _drivers.IsAudioLowLatencyEnabled();
    }

    public async Task ScanDriversAsync()
    {
        _driversLoadedOnce = true;
        BtnScanDrivers.IsEnabled = false;
        TxtDriverStatus.Text = AppSettingsService.T("กำลังตรวจสอบเวอร์ชันไดรเวอร์ GPU / LAN / Audio / USB...", "Inspecting GPU / LAN / Audio / USB drivers...");
        try
        {
            var list = await _drivers.ScanKeyDriversAsync();
            _driverItems.Clear();
            foreach (var d in list) _driverItems.Add(d);
            int outdated = list.Count(d => d.IsOutdated);
            TxtDriverStatus.Text = AppSettingsService.T(
                $"สแกนครบ {list.Count} ไดรเวอร์{(outdated > 0 ? $" · พบไดรเวอร์เก่า {outdated} ตัว" : " · ทุกตัวปกติ")}",
                $"Scanned {list.Count} driver(s){(outdated > 0 ? $" · {outdated} outdated" : " · All look healthy")}");
            RefreshDriverSwitches();
        }
        finally
        {
            BtnScanDrivers.IsEnabled = true;
        }
    }

    private async void BtnScanDrivers_Click(object sender, RoutedEventArgs e)
    {
        await ScanDriversAsync();
        LogMessage?.Invoke($"Driver Check: สแกนพบ {_driverItems.Count} รายการ");
    }

    private void TglUsbSuspend_Click(object sender, RoutedEventArgs e)
    {
        bool disable = TglUsbSuspend.IsChecked == true;
        var (ok, msg) = _drivers.SetUsbSelectiveSuspendDisabled(disable);
        if (!ok) TglUsbSuspend.IsChecked = !disable;
        TxtDriverStatus.Text = msg;
        LogMessage?.Invoke(msg);
    }

    private void TglAudioLat_Click(object sender, RoutedEventArgs e)
    {
        bool enable = TglAudioLat.IsChecked == true;
        var (ok, msg) = _drivers.SetAudioLowLatencyEnabled(enable);
        if (!ok) TglAudioLat.IsChecked = !enable;
        TxtDriverStatus.Text = msg;
        LogMessage?.Invoke(msg);
    }

    private void PollingPad_MouseMove(object sender, MouseEventArgs e)
    {
        _drivers.RecordMouseSample();
        TxtPollLive.Text = $"{_drivers.CurrentHz:0} Hz";
        TxtPollPeak.Text = $"{_drivers.PeakHz:0} Hz";
    }

    private void BtnPollReset_Click(object sender, RoutedEventArgs e)
    {
        _drivers.ResetPollingMeter();
        TxtPollLive.Text = "0 Hz";
        TxtPollPeak.Text = "0 Hz";
    }
}
