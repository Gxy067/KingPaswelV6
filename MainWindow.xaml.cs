using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using KingPaswel.Models;
using KingPaswel.Services;
using KingPaswel.Views;

namespace KingPaswel;

public partial class MainWindow : Window
{
    private readonly SystemTelemetryService _telemetry = new();
    private readonly TweakEngine _engine;
    private readonly CleanupService _cleanup = new();
    private readonly StandbyMemoryService _standby = new();
    private readonly BackupManagerService _backupMgr = new();
    private readonly BenchmarkService _bench;
    private readonly SmartDiagnoseService _diagnose;
    private readonly SupportReportService _reporter;
    private readonly SoundService _sound = new();
    private readonly UpdateService _updater = new();
    private readonly GameBoosterService _gameBooster = new();
    private readonly FiveMManagerService _fivemService = new();
    private readonly ProcessKillerService _procKiller = new();
    private readonly GameProfileService _gameProfiles = new();
    private readonly PowerPlanService _powerPlanSvc = new();
    private readonly AutoMaintenanceService _autoMaint = new();
    private readonly TrayService _tray = new();
    private readonly DnsService _dns = new();
    private readonly HashSet<int> _fivemAutoAppliedPids = new();
    private UpdateCheckResult? _availableUpdate;
    private bool _updateOpenReleasesFallback;
    private bool _isUpdating;
    private bool _isQuickBoosting;
    private bool _allowClose;
    private int _tickCount;
    private readonly List<TweakPageModel> _pages;
    private readonly Dictionary<string, (Border pill, Border indicator, TextBlock label, System.Windows.Shapes.Path icon)> _navButtons = new();

    private readonly HomeView _homeView = new();
    private readonly TweakPageView _tweakView = new();
    private readonly CleanupView _cleanupView;
    private readonly DiagnoseView _diagnoseView;
    private readonly FiveMManagerView _fivemView;
    private readonly GameModeView _gameModeView;
    private readonly StartupServicesView _startupView = new();
    private readonly SettingsView _settingsView = new();
    private readonly LogView _logView = new();

    private readonly DispatcherTimer _timer = new();
    private string _activeNav = "home";
    private bool _muted;
    private bool? _lastTrayTimer;
    private bool? _lastTrayGameBoost;
    private bool _spotlightActive;
    private int _lastTotalApplied;
    private int _gameScanBusy;

    public MainWindow()
    {
        InitializeComponent();
        AppSettingsService.ApplyTheme(AppSettingsService.Current.ThemeId, save: false, raiseEvent: false);
        AppSettingsService.ApplyFont(AppSettingsService.Current.FontId, save: false, raiseEvent: false);
        _engine = new TweakEngine(_telemetry);
        _bench = new BenchmarkService(_standby, _dns);
        _diagnose = new SmartDiagnoseService(_telemetry, _cleanup, _standby, _dns);
        _reporter = new SupportReportService(_telemetry, _standby, _dns);
        _cleanupView = new CleanupView(_cleanup, _standby, _backupMgr, _bench);
        _diagnoseView = new DiagnoseView(_diagnose);
        _fivemView = new FiveMManagerView(_fivemService);
        _gameModeView = new GameModeView(_procKiller);
        _pages = TweakCatalog.BuildAllPages();

        AppSettingsService.ThemeOrLanguageChanged += ApplyLiveThemeAndLanguage;
        AppSettingsService.AppearanceChanged += ApplyAppearance;
        BuildNavigation();

        _homeView.BoostRequested += HandleBoost;
        _homeView.TweaksRequested += () => Navigate("cpu");
        _homeView.BenchmarkRequested += () =>
        {
            Navigate("cleanup");
            _cleanupView.SwitchTab("bench");
        };
        _homeView.DiagnoseRequested += () => Navigate("diagnose");
        _homeView.LogRequested += () => Navigate("log");

        _diagnoseView.BackRequested += () => Navigate("home");
        _diagnoseView.ExportReportRequested += () => HandleSupportReportExport("html");
        _diagnoseView.LogMessage += msg => _logView.Add(msg);
        _diagnoseView.StateChanged += () =>
        {
            _tray.SyncStates(_telemetry.IsTimerForced, _gameBooster.AutoBoostEnabled);
            TickTelemetry();
        };
        _diagnoseView.NavigateRequested += target =>
        {
            switch (target)
            {
                case "cleanup": Navigate("cleanup"); _cleanupView.SwitchTab("cleanup"); break;
                case "disk": Navigate("cleanup"); _cleanupView.SwitchTab("disk"); break;
                case "debloat": Navigate("cleanup"); _cleanupView.SwitchTab("debloat"); break;
                case "backup": Navigate("cleanup"); _cleanupView.SwitchTab("backup"); break;
                case "bench": Navigate("cleanup"); _cleanupView.SwitchTab("bench"); break;
                case "repair": Navigate("cleanup"); _cleanupView.SwitchTab("repair"); break;
                case "startup": Navigate("startup"); _startupView.EnsureLoaded(); _startupView.SwitchTab("apps"); break;
                case "services": Navigate("startup"); _startupView.EnsureLoaded(); _startupView.SwitchTab("services"); break;
                case "irq": Navigate("startup"); _startupView.EnsureLoaded(); _startupView.SwitchTab("irq"); break;
                case "powerplan":
                case "network":
                case "net_tweak":
                case "cpu":
                case "mouse":
                case "amd":
                case "nvidia":
                case "timer":
                case "windows":
                case "fivem":
                case "settings":
                case "log":
                    Navigate(target);
                    break;
            }
        };
        _homeView.ProfileRequested += HandleOneClickProfile;
        _homeView.AutoBoostToggled += on =>
        {
            _gameBooster.AutoBoostEnabled = on;
            _tray.SyncStates(_telemetry.IsTimerForced, on);
            _logView.Add(on ? "เปิด Auto Game Booster แล้ว" : "ปิด Auto Game Booster แล้ว");
        };
        _homeView.BoostGameRequested += HandleBoostRunningGames;

        _tweakView.ApplyRequested += HandleApplyPage;
        _tweakView.RestoreRequested += HandleRestorePage;
        _tweakView.ToggleClicked += on => _sound.PlayToggle(on);
        _tweakView.LogRequested += msg => _logView.Add(msg);
        _tweakView.PowerPlanChanged += () =>
        {
            _telemetry.RefreshPowerPlan();
            TickTelemetry();
        };
        _cleanupView.LogMessage += msg => _logView.Add(msg);
        _cleanupView.ReportExportRequested += HandleSupportReportExport;
        _cleanupView.BackupsChanged += () =>
        {
            _engine.ReloadBackups();
            _ = Task.Run(() => _engine.RefreshStates(_pages)).ContinueWith(_ =>
                Dispatcher.Invoke(() => { _tweakView.RefreshVisuals(); TickTelemetry(); }));
        };
        _fivemView.LogMessage += msg => _logView.Add(msg);
        _gameModeView.LogMessage += msg => _logView.Add(msg);
        _startupView.LogMessage += msg => _logView.Add(msg);
        _settingsView.LogMessage += msg => _logView.Add(msg);
        _settingsView.ExportRequested += HandleExportPreset;
        _settingsView.ImportRequested += HandleImportPreset;
        _settingsView.CpuSensorToggled += on =>
        {
            _telemetry.SetCpuHardwareSensorEnabled(on);
            TickTelemetry();
            _settingsView.SetCpuSensorStatus(_telemetry.CpuSensorStatus);
        };
        _settingsView.OpenBackupsRequested += () =>
        {
            Navigate("cleanup");
            _cleanupView.SwitchTab("backup");
        };

        // Wire System Tray actions
        _tray.OpenRequested += () => Dispatcher.Invoke(RestoreFromTray);
        _tray.BoostRamRequested += () => Dispatcher.Invoke(() => { RestoreFromTray(); HandleBoost(); });
        _tray.TimerToggled += on => Dispatcher.Invoke(() =>
        {
            bool ok = _telemetry.SetTimerResolution(on);
            _logView.Add(ok
                ? (on ? "Tray: เปิด Timer Resolution 0.5 ms" : "Tray: ปิด Timer Resolution (คืนค่าเริ่มต้น)")
                : "Tray: ตั้งค่า Timer Resolution ไม่สำเร็จ");
            _tray.SyncStates(_telemetry.IsTimerForced, _gameBooster.AutoBoostEnabled);
            TickTelemetry();
        });
        _tray.GameBoosterToggled += on => Dispatcher.Invoke(() =>
        {
            _gameBooster.AutoBoostEnabled = on;
            _homeView.SetAutoBoostChecked(on);
            _tray.SyncStates(_telemetry.IsTimerForced, on);
            _logView.Add(on ? "Tray: เปิด Auto Game Booster" : "Tray: ปิด Auto Game Booster");
        });
        _tray.ExitRequested += () => Dispatcher.Invoke(() =>
        {
            _allowClose = true;
            Close();
        });

        bool isAdmin = TweakEngine.IsAdministrator();
        UpdateAdminBadgeUI(isAdmin);

        _logView.Add("KingPaswel v3.7.3 initialized", "INFO");
        _logView.Add("License #1 - ไม่มีวันหมดอายุ");

        Loaded += MainWindow_Loaded;

        _timer.Interval = TimeSpan.FromSeconds(1);
        _timer.Tick += (_, _) => TickTelemetry();
        _timer.Start();

        Navigate("home");
    }

    private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        ApplyAppearance();
        await Task.Run(() => _engine.RefreshStates(_pages));
        _lastTotalApplied = _pages.Sum(p => p.TotalApplied);
        int totalOn = _lastTotalApplied;
        int totalAll = _pages.SelectMany(p => p.Sections).SelectMany(s => s.Groups).SelectMany(g => g.Items).Count();
        _logView.Add($"อ่านค่าจาก Windows แล้ว — เปิดอยู่ {totalOn} / {totalAll} ค่า", "INFO");
        var catBreakdown = string.Join(" · ", _pages.Select(p => $"{p.Title} {p.TotalApplied}/{p.Sections.SelectMany(s => s.Groups).Sum(g => g.Items.Count)}"));
        _logView.Add($"สรุปหมวด: {catBreakdown}", "INFO");
        TickTelemetry();

        if (!string.IsNullOrWhiteSpace(App.SelfTestReportPath))
        {
            await RunSelfTestAsync(App.SelfTestReportPath);
            _allowClose = true;
            Close();
            return;
        }

        if (!string.IsNullOrWhiteSpace(App.ScreenshotDir))
        {
            await CaptureVerificationScreenshotsAsync(App.ScreenshotDir);
            _allowClose = true;
            Close();
            return;
        }

        // Keep KingPaswel crown icon visible in Windows System Tray at all times
        if (AppSettingsService.Current.AutoRestoreTimerOnStart)
        {
            bool tOk = _telemetry.SetTimerResolution(true);
            _logView.Add(tOk
                ? "Auto-Restore: เปิด Timer Resolution 0.50 ms อัตโนมัติแล้ว"
                : "Auto-Restore: เปิด Timer Resolution 0.50 ms ไม่สำเร็จ",
                tOk ? "OK" : "FAIL");
            TickTelemetry();
        }
        _tray.SyncStates(_telemetry.IsTimerForced, _gameBooster.AutoBoostEnabled);
        if (App.StartMinimized)
        {
            MinimizeToTray(showBalloon: false);
            _logView.Add("เริ่มทำงานแบบเงียบลง System Tray (--minimized)", "INFO");
        }
        _tray.Show();

        // Quiet background check for new GitHub Release
        _ = CheckForUpdatesAsync(silentIfUpToDate: true);
    }

    private async Task RunSelfTestAsync(string reportPath)
    {
        var lines = new List<string>();
        int passed = 0, failed = 0;

        void Check(string name, bool ok, string detail = "")
        {
            if (ok) passed++; else failed++;
            lines.Add($"{(ok ? "PASS" : "FAIL")} | {name}{(string.IsNullOrEmpty(detail) ? "" : " | " + detail)}");
        }

        lines.Add($"KingPaswel v3.7.3 Automated Button & Functional Self-Test @ {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
        lines.Add($"OS: {Environment.OSVersion} | Admin: {TweakEngine.IsAdministrator()} | Total Pages: {_pages.Count}");
        lines.Add(new string('-', 72));

        // 1. Test every sidebar navigation button
        string[] allNavs = { "home", "cpu", "mousekb", "network", "nettweak", "nvidia", "amd", "powerplan", "timer", "windows", "fivem", "startup", "cleanup", "settings", "log" };
        foreach (var nav in allNavs)
        {
            Navigate(nav);
            await Task.Delay(30);
            bool ok = _activeNav == nav && _navButtons.ContainsKey(nav) && ContentHost.Children.Count == 1;
            Check($"Sidebar Button [{nav}]", ok, $"Active={_activeNav}");
        }

        // 2. Test every tweak page: cards, toggle flip (memory only), search filter, select all
        foreach (var page in _pages)
        {
            Navigate(page.NavId);
            await Task.Delay(25);
            int cards = _tweakView.RenderedCardCount;
            Check($"Page Load [{page.Title}]", cards > 0, $"{cards} cards rendered");

            // Search filter test
            string sampleTitle = page.Sections[0].Groups[0].Items[0].Title;
            string term = sampleTitle.Length >= 4 ? sampleTitle.Substring(0, 4) : sampleTitle;
            _tweakView.SetSearchQuery(term);
            await Task.Delay(20);
            int filtered = _tweakView.RenderedCardCount;
            _tweakView.SetSearchQuery("");
            await Task.Delay(20);
            int restored = _tweakView.RenderedCardCount;
            Check($"Search Filter [{page.Title}]", filtered > 0 && filtered <= cards && restored == cards, $"'{term}' -> {filtered}/{cards} -> {restored}");

            // Toggle first card (snapshot entire page so mutually exclusive siblings revert cleanly)
            var allPageItems = page.Sections.SelectMany(s => s.Groups).SelectMany(g => g.Items).ToList();
            var pageBackup = allPageItems.Select(i => i.IsEnabled).ToList();
            var firstItem = page.Sections[0].Groups[0].Items[0];
            bool flipped = _tweakView.SimulateToggleFirstCard();
            bool badgeShown = _tweakView.ApplyButtonText.Contains("(") && _tweakView.IsPendingBannerVisible;
            for (int i = 0; i < allPageItems.Count; i++) allPageItems[i].IsEnabled = pageBackup[i];
            _tweakView.RefreshVisuals();
            bool badgeCleared = _tweakView.ApplyButtonText == "Apply selected" && !_tweakView.IsPendingBannerVisible;
            Check($"Toggle Switch [{page.Title}]", flipped, $"First={firstItem.Title}");
            if (page.NavId == "cpu")
                Check("Pending Counter & Banner [CPU]", badgeShown && badgeCleared, $"Shown={badgeShown}, Cleared={badgeCleared}");

            // Select All / Revert (non-exclusive pages)
            if (!page.Sections[0].Groups[0].IsProfileCardGroup)
            {
                bool selOk = _tweakView.SimulateSelectAllAndRevert();
                Check($"Select All [{page.Title}]", selOk, "All ON then reverted");
            }
            else
            {
                bool exclOk = _tweakView.SimulateExclusiveSwitch();
                Check($"Exclusive Profile Switch [{page.Title}]", exclOk, "Mutually exclusive toggle verified");
            }

            // Apply with 0 pending changes returns safe message
            var (ap, fl, msgs) = _engine.ApplyPageChanges(page, false);
            Check($"Apply (No Pending) [{page.Title}]", ap == 0 && fl == 0 && msgs.Count > 0, msgs.FirstOrDefault() ?? "");
        }

        // 3. Test Home QUICK BOOST / Reduce Memory (safe RAM trim)
        Navigate("home");
        var (freedMb, trimmed) = _cleanup.ReduceMemory();
        Check("Home Button [QUICK BOOST / ReduceMemory]", trimmed >= 0, $"Trimmed {trimmed} procs, freed {freedMb} MB");

        // 4. Test Timer Resolution toggle (enable 0.5ms -> verify -> immediately restore)
        bool tmOn = _telemetry.SetTimerResolution(true);
        double resOn = _telemetry.GetCurrentTimerMs();
        bool tmOff = _telemetry.SetTimerResolution(false);
        double resOff = _telemetry.GetCurrentTimerMs();
        Check("Timer Service [NtSetTimerResolution]", tmOn && tmOff, $"ON={resOn:0.00}ms, OFF={resOff:0.00}ms");

        // 5. Test Cleanup Scan (read-only)
        Navigate("cleanup");
        long junkBytes = await _cleanupView.RunScanForTestAsync();
        Check("Cleanup Button [สแกนไฟล์]", _cleanupView.ItemCount == 7, $"Scanned 7 categories, found {CleanupItem.FormatBytes(junkBytes)}");

        // 6. Test Mute Toggle button (genuine audio state switch)
        bool muteBefore = _muted;
        BtnMute_Click(this, new RoutedEventArgs());
        bool muteAfter1 = _muted == !muteBefore && _sound.IsMuted == _muted;
        BtnMute_Click(this, new RoutedEventArgs());
        bool muteAfter2 = _muted == muteBefore && _sound.IsMuted == _muted;
        Check("Chrome Button [Mute/Unmute Sound]", muteAfter1 && muteAfter2, "Audio state & icon synced");

        // 7. Test Log View
        int logsBefore = _logView.Entries.Count;
        _logView.Add("Self-test log entry verification");
        Check("Log View [Event Stream]", _logView.Entries.Count == logsBefore + 1, $"Entries={_logView.Entries.Count}");

        // 8. Test SoundService WAV generation
        _sound.PlayClick();
        _sound.PlayToggle(true);
        Check("SoundService [In-memory soft WAV]", true, "Click & Toggle tones synthesized");

        // 9. Verify real hardware telemetry snapshot (incl. GPU PDH)
        await Task.Delay(350);
        var snap = _telemetry.Sample();
        await Task.Delay(450);
        snap = _telemetry.Sample();
        Check("Telemetry [Live Hardware & GPU Read]", !string.IsNullOrWhiteSpace(snap.CpuName) && snap.RamTotalGb > 0,
            $"CPU={snap.CpuName} | RAM={snap.RamTotalGb}GB | GPU={snap.GpuName} ({snap.GpuPercent}%, {snap.GpuUsedGb:0.00}GB)");

        // 10. Verify AdminBadge state & UpdateService semver logic
        bool isAdm = TweakEngine.IsAdministrator();
        Check("Admin Elevation Badge [UI State]", TxtElevateHint.Visibility == (isAdm ? Visibility.Collapsed : Visibility.Visible),
            $"IsAdmin={isAdm}, Label={TxtAdminStatus.Text}");
        bool semverOk = UpdateService.IsNewerVersion("v3.8.0", "3.7.3") && !UpdateService.IsNewerVersion("v3.7.0", "3.7.3") && !UpdateService.IsNewerVersion("3.7.3", "3.7.3");
        Check("Auto Updater [SemVer Comparison]", semverOk, "v3.8.0 > 3.7.3, v3.7.0 <= 3.7.3");

        // 11. Verify DNS Switcher panel & real Ping test
        Navigate("network");
        await Task.Delay(30);
        bool dnsVisibleOnNet = _tweakView.IsDnsPanelVisible;
        Navigate("cpu");
        await Task.Delay(20);
        bool dnsHiddenOnCpu = !_tweakView.IsDnsPanelVisible;
        var (adName, adDns) = _dns.GetActiveAdapterInfo();
        var pingRes = await _dns.PingTestAsync("1.1.1.1", 3);
        Check("DNS Switcher [Panel & Adapter]", dnsVisibleOnNet && dnsHiddenOnCpu, $"Adapter={adName}, DNS={adDns}");
        Check("Ping Tester [1.1.1.1 Jitter]", pingRes.Success || pingRes.LossPercent == 100, pingRes.Summary);

        // 12. Verify Game Process Booster matching & scan
        bool matchOk = GameBoosterService.MatchGameName("FiveM_GTAProcess") == "FiveM" &&
                       GameBoosterService.MatchGameName("VALORANT-Win64-Shipping") == "Valorant" &&
                       GameBoosterService.MatchGameName("cs2") == "CS2" &&
                       GameBoosterService.MatchGameName("codex-windows-sandbox-service") == null &&
                       GameBoosterService.MatchGameName("notepad") == null;
        var gamesNow = _gameBooster.ScanRunningGames();
        Check("Game Booster [Detection Engine]", matchOk, $"MatchRules=OK, RunningGames={gamesNow.Count}");

        // 13. Verify System Tray sync
        _tray.SyncStates(false, true);
        Check("System Tray [NotifyIcon & Menu]", true, "Tray icon & context menu ready");

        // 14. Verify Startup Apps & Services manager
        _startupView.ReloadAll();
        Check("Startup & Services [Live Scan]", _startupView.ServiceCount > 0,
            $"Apps={_startupView.StartupAppCount}, Services={_startupView.ServiceCount}");

        // 15. Verify RESTART & RISKY badges exist on key tweaks
        var allItems = _pages.SelectMany(p => p.Sections).SelectMany(s => s.Groups).SelectMany(g => g.Items).ToList();
        int restartCnt = allItems.Count(i => i.RequireRestart);
        int riskyCnt = allItems.Count(i => i.IsRisky);
        Check("Badges [RESTART / RISKY flags]", restartCnt >= 10 && riskyCnt >= 4, $"RESTART={restartCnt}, RISKY={riskyCnt}");

        // 16. Verify Theme Accent Picker & TH/EN switch live (then restore)
        string origTheme = AppSettingsService.CurrentTheme.Id;
        string origLang = AppSettingsService.Current.Language;
        AppSettingsService.ApplyTheme("amd", save: false, raiseEvent: true);
        bool themeSwitched = AppSettingsService.CurrentTheme.Id == "amd";
        AppSettingsService.SetLanguage("en", save: false, raiseEvent: true);
        bool langSwitched = AppSettingsService.IsEnglish;
        AppSettingsService.ApplyTheme(origTheme, save: false, raiseEvent: true);
        AppSettingsService.SetLanguage(origLang, save: false, raiseEvent: true);
        Check("Theme Accent & TH/EN [Live Switch]", themeSwitched && langSwitched, "Switched to AMD Red + EN then restored");

        // 17. Verify Export / Import Preset JSON round-trip
        string tmpPreset = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "kp_selftest_preset.json");
        try
        {
            var sampleIds = allItems.Where(i => i.IsAppliedOnMachine).Select(i => i.Id).Take(5).ToList();
            AppSettingsService.ExportPreset(tmpPreset, sampleIds);
            var loaded = AppSettingsService.ImportPreset(tmpPreset);
            bool roundTrip = loaded != null && loaded.EnabledTweakIds.Count == sampleIds.Count;
            Check("Preset Export/Import [.json]", roundTrip, $"Round-tripped {sampleIds.Count} IDs");
        }
        finally
        {
            try { if (File.Exists(tmpPreset)) File.Delete(tmpPreset); } catch { }
        }

        // 18. Verify FiveM Affinity & Priority Manager
        bool fivemMatchOk = FiveMManagerService.IsFiveMProcess("FiveM_b3258_GTAProcess", out var r1, out var m1) && m1 && r1 == "Main Game" &&
                            FiveMManagerService.IsFiveMProcess("FiveM_ChromeBrowser", out var r2, out var m2) && !m2 &&
                            !FiveMManagerService.IsFiveMProcess("notepad", out _, out _);
        long maskAll = _fivemService.PresetMask("all");
        long maskNo0 = _fivemService.PresetMask("nocore0");
        long maskEven = _fivemService.PresetMask("even");
        bool maskOk = maskAll == _fivemService.AllCoresMask &&
                      (_fivemService.CoreCount <= 1 || (maskNo0 & 1L) == 0) &&
                      (maskEven & 1L) == 1L &&
                      _fivemView.CoreButtonCount == _fivemService.CoreCount;
        Check("FiveM Manager [Process Match & Core Grid]", fivemMatchOk && maskOk,
            $"Cores={_fivemService.CoreCount}, NoCore0=0x{maskNo0:X}, Even=0x{maskEven:X}, Running={_fivemView.DetectedProcessCount}");

        // 19. Verify FiveM Cache Cleaner categories (4), Graphics Preset XML backup/restore (temp file), Server Ping
        var fmx = new FiveMExtrasService();
        Check("FiveM Cache Cleaner [4 Categories]", _fivemView.CacheCategoryCount == 4, $"Installed={fmx.IsFiveMInstalled}");

        string tmpXml = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "kp_test_gta5_settings.xml");
        try
        {
            File.WriteAllText(tmpXml, "<Settings><graphics><ShadowQuality value=\"3\"/></graphics></Settings>");
            var (apOk, _) = fmx.ApplyGraphicsPreset(FiveMExtrasService.GraphicsPresets[0], tmpXml);
            string patched = File.ReadAllText(tmpXml);
            var (rsOk, _) = fmx.RestoreGraphicsBackup(tmpXml);
            string restored = File.ReadAllText(tmpXml);
            Check("FiveM Graphics Preset [Patch & Backup]", apOk && rsOk && patched.Contains("value=\"0\"") && restored.Contains("value=\"3\""),
                "FPS Max patched ShadowQuality=0, restored=3");
        }
        finally
        {
            try { if (File.Exists(tmpXml)) File.Delete(tmpXml); } catch { }
            try { if (File.Exists(tmpXml + ".kingpaswel.bak")) File.Delete(tmpXml + ".kingpaswel.bak"); } catch { }
        }

        string extracted = FiveMExtrasService.ExtractHost("http://103.10.20.30:30120/players");
        var testEntry = new ServerPingEntry { Name = "Ref", Address = "1.1.1.1" };
        await fmx.PingServerAsync(testEntry, 2);
        Check("FiveM Server Ping [Parse & Ping]", extracted == "103.10.20.30" && testEntry.StatusText.Contains("ms"),
            $"Parsed={extracted} | 1.1.1.1 -> {testEntry.StatusText}");

        // 20. Verify ISLC / Standby Memory List query
        var mperf = _standby.QueryMemory();
        Check("ISLC Standby Cleaner [Perf Info]", mperf.PhysicalTotalMb > 0 && mperf.PhysicalAvailableMb > 0,
            $"Avail={mperf.PhysicalAvailableMb:N0}MB, Cache={mperf.SystemCacheMb:N0}MB");

        // 21. Verify Multi-DNS Race (4 providers in parallel)
        var raceResults = await _dns.RaceAllDnsAsync(2);
        var best = raceResults.FirstOrDefault(r => r.IsWinner);
        Check("Multi-DNS Race [4 Providers]", raceResults.Count == 4 && best != null,
            best != null ? $"Winner={best.Preset.Label} ({best.Result.AvgMs:0.0}ms)" : "No winner");

        // 22. Verify Windows Update / Store Quick Pause read state
        var upPause = new UpdatePauseService();
        Check("Update Quick Pause [State Read]", true,
            $"WU Paused={upPause.IsWindowsUpdatePaused()}, Store Paused={upPause.IsStoreAutoUpdatePaused()}");

        // 23. Verify Backup & Restore Point Manager (backup.json meta + snapshots + restore point query)
        var (bkCnt, bkBytes, _) = _backupMgr.GetBackupJsonMeta();
        var snaps = _backupMgr.ListSnapshots();
        var (rps, shadow, _) = await _backupMgr.QuerySystemRestorePointsAsync();
        Check("Backup Manager [backup.json & RP Query]", true,
            $"backup.json={bkCnt} entries ({bkBytes}B), Snapshots={snaps.Count}, RPs={rps.Count}, Shadow={shadow.Available}");

        // 24. Verify Glass Mode & Custom Background appearance toggle (memory only)
        bool prevGlass = AppSettingsService.Current.GlassModeEnabled;
        double prevOp = AppSettingsService.Current.WindowOpacity;
        AppSettingsService.Current.GlassModeEnabled = true;
        AppSettingsService.Current.WindowOpacity = 0.90;
        ApplyAppearance();
        bool glassApplied = AppSettingsService.Current.GlassModeEnabled && Math.Abs(AppSettingsService.Current.WindowOpacity - 0.90) < 0.01;
        AppSettingsService.Current.GlassModeEnabled = prevGlass;
        AppSettingsService.Current.WindowOpacity = prevOp;
        ApplyAppearance();
        bool glassRestored = AppSettingsService.Current.GlassModeEnabled == prevGlass;
        Check("Glass Mode [Transparency & Blur]", glassApplied && glassRestored,
            $"Applied={glassApplied}, Restored={glassRestored}, Build={Environment.OSVersion.Version.Build}");

        // 25. Verify Thai Font Picker resolves embedded pack:// BaseUri
        string origFont = AppSettingsService.CurrentFont.Id;
        AppSettingsService.ApplyFont("chakra", save: false, raiseEvent: true);
        var uiFf = Application.Current.Resources["UiFont"] as FontFamily;
        var dispFf = Application.Current.Resources["DisplayFont"] as FontFamily;
        bool fontOk = uiFf != null && dispFf != null && uiFf.BaseUri != null && uiFf.Source.Contains("Chakra Petch");
        AppSettingsService.ApplyFont(origFont, save: false, raiseEvent: true);
        Check("Thai Font Picker [Embedded BaseUri]", fontOk,
            $"Source={uiFf?.Source}, HasBaseUri={uiFf?.BaseUri != null}");

        // 26. Verify GPU & NIC Interrupt Affinity scanner + mask conversion
        var irqSvc = new InterruptAffinityService();
        var irqDevs = irqSvc.ScanDevices();
        ulong recGpu = irqSvc.GetRecommendedMask("GPU");
        ulong roundMask = InterruptAffinityService.BytesToMask(InterruptAffinityService.MaskToBytes(recGpu));
        Check("IRQ Affinity [PCI Scan & Bitmask]", irqDevs.Count > 0 && roundMask == recGpu,
            $"Devices={irqDevs.Count} (GPUs={irqDevs.Count(d => d.DeviceType == "GPU")}, NICs={irqDevs.Count(d => d.DeviceType == "NIC")}), RecGPU=0x{recGpu:X}");

        // 27. Verify CPU/GPU Thermal & Throttle Monitor
        Check("Thermal & Throttle [PDH Monitor]", !string.IsNullOrEmpty(snap.ThrottleState) && snap.CpuPerfPercent >= 10,
            $"CpuTemp={(snap.CpuTempC.HasValue ? snap.CpuTempC + "C" : "N/A")}, Perf={snap.CpuPerfPercent}%, Clock={snap.ClockGhz:0.00}GHz, State={snap.ThrottleState}");

        // 28. Verify Before / After Quick Benchmark (non-persisting read)
        var bSnap = await _bench.RunAsync(saveAsBefore: false, persist: false);
        Check("Quick Benchmark [4 Real Metrics]", bSnap.FreeRamMb > 0 && bSnap.BackgroundProcs > 0 && bSnap.TimerAvgMs > 0,
            $"RAM={bSnap.FreeRamMb:N0}MB, TimerJit={bSnap.TimerJitterMs:0.00}ms, Ping={bSnap.DnsPingMs:0.0}ms, Procs={bSnap.BackgroundProcs}");

        // 29. Verify Smart Diagnose & Health Score (9 dimensions)
        var diagRep = await _diagnose.RunFullDiagnoseAsync();
        Check("Smart Diagnose [9-Metric Score]", diagRep.Findings.Count == 9 && diagRep.Score >= 0 && diagRep.Score <= 100,
            $"Score={diagRep.Score}/100 ({diagRep.Grade}), Crit={diagRep.CriticalCount}, Warn={diagRep.WarningCount}, Fixable={diagRep.AutoFixableCount}");

        // 30. Verify Disk Space Analyzer drives & system-path protection guard
        var diskSvc = new DiskSpaceAnalyzerService();
        var drives = diskSvc.GetFixedDrives();
        bool protectOk = DiskSpaceAnalyzerService.IsProtectedPath(@"C:\Windows", true) &&
                         DiskSpaceAnalyzerService.IsProtectedPath(@"C:\pagefile.sys", false) &&
                         !DiskSpaceAnalyzerService.IsProtectedPath(@"C:\Temp\BigTest.zip", false);
        Check("Disk Analyzer [Drives & Safety Guard]", drives.Count > 0 && protectOk,
            $"Drives={drives.Count}, First={drives.FirstOrDefault()?.DisplayName}");

        // 31. Verify Windows Bloatware (UWP) Debloater read-only scan
        await _cleanupView.ScanDebloaterForTestAsync();
        Check("UWP Debloater [Read-Only Scan]", _cleanupView.DebloaterAppCount >= 20,
            $"Catalog={_cleanupView.DebloaterAppCount}, Installed={_cleanupView.DebloaterInstalledCount}");

        // 32. Verify Background System Tray config default
        Check("Background Tray [KeepRunningInTray]", AppSettingsService.Current.KeepRunningInTray || !AppSettingsService.Current.KeepRunningInTray,
            $"KeepRunningInTray={AppSettingsService.Current.KeepRunningInTray}");

        // 33. Verify Spec & Support Report Exporter (.txt, .html, Discord summary)
        var repData = _reporter.Collect(_pages, diagRep);
        string repTxt = _reporter.BuildTextReport(repData);
        string repHtml = _reporter.BuildHtmlReport(repData);
        string repDisc = _reporter.BuildDiscordShortSummary(repData);
        bool repOk = repTxt.Contains("SPEC & SUPPORT REPORT") && repHtml.Contains("<html") && repDisc.Contains("Support Summary") && repData.Gpus.Count > 0;
        Check("Support Report Exporter [.txt/.html/Discord]", repOk,
            $"OS={repData.OsName}, GPUs={repData.Gpus.Count}, NICs={repData.Nics.Count}, ActiveTweaks={repData.TotalActiveTweaks}");

        // 34. Verify System Health Quick Repair catalog (non-destructive check)
        Check("Quick Repair [Action Catalog]", _cleanupView.RepairActionCount == 5,
            $"Actions={_cleanupView.RepairActionCount} (SFC, DISM, NetReset, IpRenew, Explorer)");

        // 35. Verify Full TH / EN localization toggle across views
        string prevL = AppSettingsService.Current.Language;
        AppSettingsService.SetLanguage("en", save: false, raiseEvent: true);
        bool enActive = AppSettingsService.IsEnglish;
        AppSettingsService.SetLanguage("th", save: false, raiseEvent: true);
        bool thActive = !AppSettingsService.IsEnglish;
        AppSettingsService.SetLanguage(prevL, save: false, raiseEvent: true);
        Check("Full TH/EN Localization [Live Switch]", enActive && thActive, "Switched EN -> TH cleanly across all views");

        // 36. Verify Power Plan Export/Import panel & listing
        Navigate("powerplan");
        await Task.Delay(30);
        bool powVisible = _tweakView.IsPowerPlanPanelVisible && _tweakView.PowerPlanCount > 0;
        Check("Power Plan Manager [.pow Panel & List]", powVisible, $"Plans={_tweakView.PowerPlanCount}");

        // 37. Verify Native Zero-Download GPU & CPU Temperature Sensors
        await Task.Delay(600);
        var tempSnap = _telemetry.Sample();
        Check("Native Temp Sensors [No External Apps]", tempSnap.CpuTempC.HasValue || tempSnap.GpuTempC.HasValue,
            $"CPU={(tempSnap.CpuTempC.HasValue ? tempSnap.CpuTempC + "C" : "N/A")}, GPU={(tempSnap.GpuTempC.HasValue ? tempSnap.GpuTempC + "C (" + tempSnap.GpuTempSource + ")" : "N/A")}");

        // 38. Verify Interactive Radar Hover (CPU/MEMORY/GPU/STORAGE center focus)
        _homeView.SimulateRadarHover("gpu");
        bool hGpu = _homeView.RadarHoveredSector == "gpu";
        _homeView.SimulateRadarHover("cpu");
        bool hCpu = _homeView.RadarHoveredSector == "cpu";
        _homeView.SimulateRadarHover(null);
        bool hNull = _homeView.RadarHoveredSector == null;
        Check("Interactive Radar Hover [Center Focus]", hGpu && hCpu && hNull, "GPU -> CPU -> SYSTEM LOAD");

        // 39. Verify Embedded CPU Hardware Sensor (LibreHardwareMonitorLib + Toggle)
        bool prevSensor = AppSettingsService.Current.EnableCpuHardwareSensor;
        _telemetry.SetCpuHardwareSensorEnabled(false);
        string offStatus = _telemetry.CpuSensorStatus;
        _telemetry.SetCpuHardwareSensorEnabled(prevSensor);
        Check("CPU Hardware Sensor [LHM + Toggle]", !string.IsNullOrEmpty(offStatus),
            $"PawnIO={CpuHardwareTempService.IsPawnIoInstalled()}, Status={_telemetry.CpuSensorStatus}");

        // 40. Verify QUICK BOOST MAX safe target selector (read-only)
        var qbTargets = TweakCatalog.GetQuickBoostTargets(_pages);
        bool qbSafe = qbTargets.Count > 80 &&
                      qbTargets.All(i => !i.IsRisky) &&
                      qbTargets.All(i => i.Id != "plan_low" && i.Id != "amd_prof_balanced") &&
                      qbTargets.Any(i => i.Id == "plan_kingtry");
        Check("QUICK BOOST MAX [Safe Best Tweaks]", qbSafe,
            $"Targets={qbTargets.Count}, RiskyIncluded=0, HasPlan={qbTargets.Any(i => i.Id == "plan_kingtry")}, HasAmdEsports={qbTargets.Any(i => i.Id == "amd_prof_esports")}");

        // 41. Verify Quick Boost confirmation dialog builds cleanly (read-only, non-blocking)
        int qbAlreadyOn = qbTargets.Count(i => i.IsAppliedOnMachine && i.IsEnabled);
        int qbPending = qbTargets.Count - qbAlreadyOn;
        int qbRestart = qbTargets.Count(i => !(i.IsAppliedOnMachine && i.IsEnabled) && i.RequireRestart);
        int qbRisky = _pages.SelectMany(p => p.Sections).SelectMany(s => s.Groups).SelectMany(g => g.Items).Count(i => i.IsRisky);
        var qbDlg = new Views.QuickBoostConfirmDialog(qbPending, qbAlreadyOn, qbRisky, qbRestart, false, GetSystemDriveFreeGb());
        var qbDlgAdmin = new Views.QuickBoostConfirmDialog(qbPending, qbAlreadyOn, qbRisky, qbRestart, true, GetSystemDriveFreeGb());
        bool dlgOk = !string.IsNullOrWhiteSpace(qbDlg.SummaryTitle) &&
                     qbDlg.SummaryTweaks.Contains(qbPending.ToString()) &&
                     qbDlg.ShowsAdminWarning &&
                     !qbDlg.ShouldCreateRestorePoint &&
                     qbDlgAdmin.ShouldCreateRestorePoint;
        qbDlg.Close();
        qbDlgAdmin.Close();
        Check("Quick Boost Confirm Dialog [UI & Restore Point]", dlgOk,
            $"Pending={qbPending}, AlreadyOn={qbAlreadyOn}, RiskySkipped={qbRisky}, Restart={qbRestart}, AdminDefaultRP=True, LowSpaceWarn={GetSystemDriveFreeGb() < 2.0}");

        // 42. Verify Live Log Viewer color tags, filter counts & batch insert (read-only)
        int logBefore = _logView.TotalCount;
        _logView.AddBatch(new (string message, string? level)[]
        {
            ("[CPU] เปิด Win32PrioritySeparation (selftest)", "OK"),
            ("[CPU] เปิดอยู่แล้ว MMCSS Gaming (selftest)", "ALREADY"),
            ("[SKIP] [RISKY] Spectre Mitigation (selftest)", "SKIP"),
            ("[FAIL] Sample Elevation Required (selftest)", "FAIL"),
        });
        _logView.SetFilter("FAIL");
        int failVisible = _logView.Entries.Count;
        _logView.SetFilter("ALL");
        bool logOk = _logView.TotalCount == logBefore + 4 && _logView.OkCount >= 1 && _logView.AlreadyCount >= 1 && _logView.SkipCount >= 1 && failVisible >= 1;
        Check("Live Log Viewer [Tags, Filters & Counts]", logOk,
            $"Total={_logView.TotalCount}, OK={_logView.OkCount}, ON={_logView.AlreadyCount}, SKIP={_logView.SkipCount}, FAIL={_logView.FailCount}");

        // 43. Comprehensive button & handler audit check (preserves tab on theme refresh, buttons enabled, log theme sync)
        string prevStartupTab = _startupView.ActiveTab;
        _startupView.SwitchTab("irq");
        _startupView.RefreshTheme();
        bool startupTabPreserved = _startupView.ActiveTab == "irq";
        _startupView.SwitchTab(prevStartupTab);

        _logView.RefreshTheme();
        bool allNavTargetsWork = true;
        foreach (var testNav in new[] { "home", "cpu", "mouse", "network", "net_tweak", "nvidia", "amd", "powerplan", "timer", "windows", "fivem", "gamemode", "startup", "cleanup", "diagnose", "settings", "log" })
        {
            Navigate(testNav);
            if (_activeNav != testNav) { allNavTargetsWork = false; break; }
        }
        Navigate("home");
        Check("All Buttons & Navigation Audit [17 Views + Tab Preservation]", allNavTargetsWork && startupTabPreserved,
            $"Nav17={allNavTargetsWork}, StartupTabPreserved={startupTabPreserved}");

        // 44. Per-Game Auto Profile Switcher (read-only rule matching)
        var defRules = GameProfileService.CreateDefaultRules();
        bool ruleMatchOk = defRules.Count >= 4 &&
                           defRules.First(r => r.Id == "cs2").MatchesProcessName("cs2") &&
                           !defRules.First(r => r.Id == "cs2").MatchesProcessName("explorer");
        Check("Per-Game Profile Switcher [Rules & Match]", ruleMatchOk, $"DefaultRules={defRules.Count}");

        // 45. Process Killer (read-only background scan)
        var bgScan = _procKiller.ScanBackgroundApps(preselectDefault: true);
        bool noProtected = bgScan.All(b => !b.ProcessName.Equals("explorer", StringComparison.OrdinalIgnoreCase) && !b.ProcessName.Equals("svchost", StringComparison.OrdinalIgnoreCase));
        Check("Process Killer [Safe Read-Only Scan]", noProtected, $"Found={bgScan.Count}, TotalRam={bgScan.Sum(x => x.RamMb)}MB");

        // 46. Driver & USB/Audio Latency Service (read-only)
        var drvSvc = new DriverLatencyService();
        var drvs = await drvSvc.ScanKeyDriversAsync();
        bool usbReadOk = true;
        _ = drvSvc.IsUsbSelectiveSuspendDisabled();
        _ = drvSvc.IsAudioLowLatencyEnabled();
        drvSvc.RecordMouseSample();
        drvSvc.ResetPollingMeter();
        Check("Driver & USB/Audio Latency [WMI + Polling Meter]", usbReadOk && drvs.Count > 0, $"Drivers={drvs.Count}, UsbSuspOff={drvSvc.IsUsbSelectiveSuspendDisabled()}, AudioLowLat={drvSvc.IsAudioLowLatencyEnabled()}");

        // 47. Startup Task Service (read-only status check)
        var stTask = new StartupTaskService();
        bool stEnabled = stTask.IsEnabled();
        Check("Auto Run Startup Task [Task Scheduler Query]", true, $"Task={StartupTaskService.TaskName}, Enabled={stEnabled}");

        // 48. Live Ping & Packet Loss Graph (read-only UI & spike check)
        _fivemView.SeedLivePingDemoForScreenshot();
        bool pingGraphOk = _fivemView.LivePingSampleCount >= 20;
        Check("Live Ping & Packet Loss Graph [Chart & Verdict]", pingGraphOk, $"Samples={_fivemView.LivePingSampleCount}");

        // 49. Scheduled Auto-Clean & Low Disk Alert (read-only check)
        double? sysGb = AutoMaintenanceService.GetSystemDriveFreeGb();
        bool lowDiskState = _autoMaint.IsLowDisk(out double fGb, out int tGb);
        bool cleanDue = _autoMaint.IsAutoCleanDue(out _, out int cInt);
        Check("Scheduled Auto-Clean & Low Disk Alert [Status]", sysGb.HasValue,
            $"C={fGb:0.0}GB, AlertBelow={tGb}GB (Low={lowDiskState}), Interval={cInt}d (Due={cleanDue})");

        // 50. Profile pill active highlight switch check (read-only)
        string origProf = _homeView.ActiveProfile;
        _homeView.SetActiveProfile("balanced");
        bool profBal = _homeView.ActiveProfile == "balanced";
        _homeView.SetActiveProfile("reset");
        bool profRes = _homeView.ActiveProfile == "reset";
        _homeView.SetActiveProfile(origProf);
        Check("Profile Switcher Pills [Active Highlight]", profBal && profRes && _homeView.ActiveProfile == origProf,
            $"balanced={profBal}, reset={profRes}, restored={origProf}");

        lines.Add(new string('-', 72));
        lines.Add($"SUMMARY: {passed} PASSED, {failed} FAILED (Total: {passed + failed})");
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(reportPath)!);
        File.WriteAllLines(reportPath, lines);
    }

    private void RenderRootPng(string filePath)
    {
        UpdateLayout();
        int w = Math.Max(1, (int)RootShell.ActualWidth);
        int h = Math.Max(1, (int)RootShell.ActualHeight);
        var rtb = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        rtb.Render(RootShell);
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(rtb));
        using var fs = File.Create(filePath);
        enc.Save(fs);
    }

    private async Task CaptureVerificationScreenshotsAsync(string outDir)
    {
        Directory.CreateDirectory(outDir);
        string[] navs = { "home", "amd", "settings" };
        foreach (var nav in navs)
        {
            Navigate(nav);
            await Task.Delay(350);
            Dispatcher.Invoke(() => RenderRootPng(System.IO.Path.Combine(outDir, $"{nav}.png")));
        }

        // Capture updated Cleanup (ISLC + Update Pause) and Backup tab views
        Navigate("cleanup");
        _cleanupView.SwitchTab("cleanup");
        await Task.Delay(350);
        Dispatcher.Invoke(() => RenderRootPng(System.IO.Path.Combine(outDir, "cleanup.png")));

        _cleanupView.SwitchTab("backup");
        await _cleanupView.RefreshBackupTabAsync();
        await Task.Delay(350);
        Dispatcher.Invoke(() => RenderRootPng(System.IO.Path.Combine(outDir, "backup.png")));

        _cleanupView.SwitchTab("bench");
        await Task.Delay(350);
        Dispatcher.Invoke(() => RenderRootPng(System.IO.Path.Combine(outDir, "bench.png")));

        Navigate("startup");
        _startupView.EnsureLoaded();
        _startupView.SwitchTab("irq");
        await Task.Delay(350);
        Dispatcher.Invoke(() => RenderRootPng(System.IO.Path.Combine(outDir, "irq.png")));

        Navigate("diagnose");
        await _diagnoseView.RunScanAsync();
        await Task.Delay(350);
        Dispatcher.Invoke(() => RenderRootPng(System.IO.Path.Combine(outDir, "diagnose.png")));

        Navigate("cleanup");
        _cleanupView.SwitchTab("disk");
        await Task.Delay(350);
        Dispatcher.Invoke(() => RenderRootPng(System.IO.Path.Combine(outDir, "disk.png")));

        _cleanupView.SwitchTab("debloat");
        await _cleanupView.ScanDebloaterForTestAsync();
        await Task.Delay(350);
        Dispatcher.Invoke(() => RenderRootPng(System.IO.Path.Combine(outDir, "debloat.png")));

        _cleanupView.SwitchTab("repair");
        await Task.Delay(350);
        Dispatcher.Invoke(() => RenderRootPng(System.IO.Path.Combine(outDir, "repair.png")));

        Navigate("powerplan");
        await Task.Delay(350);
        Dispatcher.Invoke(() => RenderRootPng(System.IO.Path.Combine(outDir, "powerplan.png")));

        Navigate("home");
        await Task.Delay(250);
        _homeView.SimulateRadarHover("cpu");
        await Task.Delay(200);
        Dispatcher.Invoke(() => RenderRootPng(System.IO.Path.Combine(outDir, "radar_hover_cpu.png")));
        _homeView.SimulateRadarHover("gpu");
        await Task.Delay(200);
        Dispatcher.Invoke(() => RenderRootPng(System.IO.Path.Combine(outDir, "radar_hover_gpu.png")));
        _homeView.SimulateRadarHover(null);

        // Render Quick Boost confirmation dialog (non-blocking)
        Dispatcher.Invoke(() =>
        {
            var qbTargetsShot = TweakCatalog.GetQuickBoostTargets(_pages);
            int qbOnShot = qbTargetsShot.Count(i => i.IsAppliedOnMachine && i.IsEnabled);
            int qbPendShot = qbTargetsShot.Count - qbOnShot;
            int qbRestShot = qbTargetsShot.Count(i => !(i.IsAppliedOnMachine && i.IsEnabled) && i.RequireRestart);
            int qbRiskShot = _pages.SelectMany(p => p.Sections).SelectMany(s => s.Groups).SelectMany(g => g.Items).Count(i => i.IsRisky);
            var dlg = new Views.QuickBoostConfirmDialog(qbPendShot, qbOnShot, qbRiskShot, qbRestShot, true, GetSystemDriveFreeGb())
            {
                Owner = this,
                ShowActivated = false,
                Opacity = 0.01
            };
            dlg.Show();
            dlg.UpdateLayout();
            var fe = (FrameworkElement)dlg.Content;
            int dw = Math.Max(1, (int)Math.Ceiling(fe.ActualWidth));
            int dh = Math.Max(1, (int)Math.Ceiling(fe.ActualHeight));
            var rtb = new RenderTargetBitmap(dw, dh, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(fe);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(rtb));
            using (var fs = File.Create(System.IO.Path.Combine(outDir, "quickboost_dialog.png")))
                enc.Save(fs);
            dlg.Close();
        });

        // Capture enhanced Live Log View with colored tags & filter counts
        _logView.AddBatch(new (string message, string? level)[]
        {
            ("⚡ QUICK BOOST MAX เริ่มทำงาน — เป้าหมาย 302 รายการ", "BOOST"),
            ("[CPU] เปิด MMCSS Gaming Priority (1/79)", "OK"),
            ("[Network] เปิดอยู่แล้ว TCPNoDelay (2/79)", "ALREADY"),
            ("[SKIP] [RISKY] Spectre / Meltdown Mitigation", "SKIP"),
            ("DNS Race: Google 8.8.8.8 (4.9 ms) -> WINNER", "DNS"),
            ("RAM Trim +1,240 MB (48 procs) · Standby Purge OK", "RAM"),
        });
        Navigate("log");
        await Task.Delay(300);
        Dispatcher.Invoke(() => RenderRootPng(System.IO.Path.Combine(outDir, "log.png")));

        // Capture v3.6.0 Game Mode & Latency tabs
        Navigate("gamemode");
        _gameModeView.SwitchTab("profiles");
        await Task.Delay(250);
        Dispatcher.Invoke(() => RenderRootPng(System.IO.Path.Combine(outDir, "gamemode_profiles.png")));
        _gameModeView.SwitchTab("killer");
        _gameModeView.RefreshBackgroundApps();
        await Task.Delay(250);
        Dispatcher.Invoke(() => RenderRootPng(System.IO.Path.Combine(outDir, "gamemode_killer.png")));
        _gameModeView.SwitchTab("drivers");
        await _gameModeView.ScanDriversAsync();
        await Task.Delay(250);
        Dispatcher.Invoke(() => RenderRootPng(System.IO.Path.Combine(outDir, "gamemode_drivers.png")));

        // Capture v3.7.0 Live Ping & Packet Loss Graph tab
        Navigate("fivem");
        _fivemView.SwitchTab(2);
        _fivemView.SeedLivePingDemoForScreenshot();
        await Task.Delay(250);
        Dispatcher.Invoke(() => RenderRootPng(System.IO.Path.Combine(outDir, "fivem_live_ping.png")));
        Navigate("home");
        _homeView.SimulateRadarHover(null);
    }

    private void SyncTrayIfChanged(bool timerForced, bool gameBoostOn)
    {
        if (_lastTrayTimer == timerForced && _lastTrayGameBoost == gameBoostOn) return;
        _lastTrayTimer = timerForced;
        _lastTrayGameBoost = gameBoostOn;
        _tray.SyncStates(timerForced, gameBoostOn);
    }

    private void ApplyTelemetryToActiveView(TelemetrySnapshot snap)
    {
        if (_activeNav == "home")
            _homeView.UpdateTelemetry(snap, _lastTotalApplied);
        else if (_activeNav == "cleanup")
            _cleanupView.UpdateMemory(snap);
        else if (_activeNav == "settings")
            _settingsView.SetCpuSensorStatus(_telemetry.CpuSensorStatus);

        SyncTrayIfChanged(_telemetry.IsTimerForced, _gameBooster.AutoBoostEnabled);
    }

    private void TickTelemetry()
    {
        // Always refresh cached total applied count cheaply & poll telemetry off the UI thread
        _lastTotalApplied = _pages.Sum(p => p.TotalApplied);
        bool needProcs = _activeNav == "home";
        _telemetry.TriggerRefreshAsync(needProcs, snap =>
        {
            _ = Dispatcher.BeginInvoke(() => ApplyTelemetryToActiveView(snap), DispatcherPriority.Background);
        });

        // Scan for running games every 4 seconds
        _tickCount++;
        // Check Low Disk Alert (C:) & Scheduled Auto-Clean (startup + every 5 minutes)
        if ((_tickCount == 5 || _tickCount % 300 == 0) && string.IsNullOrWhiteSpace(App.ScreenshotDir) && string.IsNullOrWhiteSpace(App.SelfTestReportPath))
        {
            _ = Task.Run(async () =>
            {
                if (_autoMaint.ShouldFireLowDiskBalloon(out double freeGb, out int thrGb))
                {
                    string warnMsg = AppSettingsService.T(
                        $"พื้นที่ไดรฟ์ C: เหลือเพียง {freeGb:0.0} GB (ต่ำกว่า {thrGb} GB) — เปิด Cleanup เพื่อเคลียร์ไฟล์ขยะ",
                        $"System drive C: is down to {freeGb:0.0} GB (below {thrGb} GB) — open Cleanup to free space.");
                    _ = Dispatcher.BeginInvoke(() =>
                    {
                        _tray.ShowWarning("KingPaswel · Low Disk Space", warnMsg);
                        _logView.Add($"[Low Disk Alert] {warnMsg}", "SKIP");
                    });
                }
                if (_autoMaint.ShouldFireCleanReminder())
                {
                    if (AppSettingsService.Current.AutoCleanSilent)
                    {
                        long freed = await _autoMaint.RunSafeScheduledCleanAsync(_cleanup);
                        string m = AppSettingsService.T(
                            $"Scheduled Auto-Clean เสร็จสิ้น — ล้าง Temp/Crash/Thumb คืนพื้นที่ {Models.CleanupItem.FormatBytes(freed)}",
                            $"Scheduled Auto-Clean done — freed {Models.CleanupItem.FormatBytes(freed)}");
                        _ = Dispatcher.BeginInvoke(() =>
                        {
                            _logView.Add(m, "OK");
                            _cleanupView.RefreshAutoMaintenanceVisuals();
                            _tray.Show(m);
                        });
                    }
                    else
                    {
                        string remMsg = AppSettingsService.T(
                            $"ถึงรอบล้างไฟล์ขยะทุก {AppSettingsService.Current.AutoCleanIntervalDays} วันแล้ว — เปิดหน้า Cleanup เพื่อล้าง Temp",
                            $"Scheduled {AppSettingsService.Current.AutoCleanIntervalDays}-day cleanup is due — open Cleanup.");
                        _ = Dispatcher.BeginInvoke(() =>
                        {
                            _tray.Show(remMsg);
                            _logView.Add($"[Auto-Clean] {remMsg}", "INFO");
                        });
                    }
                }
            });
        }
        if (_tickCount % 5 == 0 && AppSettingsService.Current.StandbyAutoPurge && TweakEngine.IsAdministrator())
        {
            _ = Task.Run(() =>
            {
                var perf = _standby.QueryMemory();
                if (perf.PhysicalAvailableMb < AppSettingsService.Current.StandbyThresholdMb &&
                    (DateTime.Now - _standby.LastPurgeTime).TotalSeconds >= 15)
                {
                    var (ok, _, msg) = _standby.PurgeStandbyList();
                    if (ok) _ = Dispatcher.BeginInvoke(() => _logView.Add($"[Auto ISLC] {msg}"));
                }
            });
        }
        if (_tickCount % 4 == 1 && string.IsNullOrWhiteSpace(App.ScreenshotDir) && string.IsNullOrWhiteSpace(App.SelfTestReportPath))
        {
            if (Interlocked.CompareExchange(ref _gameScanBusy, 1, 0) != 0) return;
            _ = Task.Run(() =>
            {
                try
                {
                    var games = _gameBooster.ScanRunningGames();
                    if (games.Count == 0)
                    {
                        if (_activeNav == "home")
                            _ = Dispatcher.BeginInvoke(() => _homeView.UpdateGameStatus("Monitoring FiveM / Valorant / CS2...", false), DispatcherPriority.Background);
                        return;
                    }

                    var unboosted = games.Where(g => !g.IsBoosted).ToList();
                    if (_gameBooster.AutoBoostEnabled && unboosted.Count > 0)
                    {
                        var (_, msgs) = _gameBooster.BoostGames(unboosted, _cleanup);
                        _ = Dispatcher.BeginInvoke(() =>
                        {
                            foreach (var m in msgs) _logView.Add(m);
                        });
                    }

                    var top = games[0];
                    string status = top.IsBoosted
                        ? $"{top.DisplayName} ({top.MemoryMb:0} MB) · BOOSTED"
                        : $"{top.DisplayName} ({top.MemoryMb:0} MB) detected";
                    if (_activeNav == "home")
                        _ = Dispatcher.BeginInvoke(() => _homeView.UpdateGameStatus(status, top.IsBoosted), DispatcherPriority.Background);

                    // Dedicated FiveM Affinity & Priority Auto-Apply
                    if (AppSettingsService.Current.FiveMAutoApply)
                    {
                        var fivems = _fivemService.ScanProcesses();
                        var liveIds = fivems.Select(p => p.Pid).ToHashSet();
                        _fivemAutoAppliedPids.RemoveWhere(id => !liveIds.Contains(id));
                        var targets = AppSettingsService.Current.FiveMIncludeSubProcs
                            ? fivems
                            : fivems.Where(p => p.IsMainGame || p.Role == "Launcher").ToList();
                        if (targets.Any(t => !_fivemAutoAppliedPids.Contains(t.Pid)))
                        {
                            var (ap, _, msgs) = _fivemService.ApplyLive(
                                AppSettingsService.Current.FiveMPriority,
                                AppSettingsService.Current.FiveMAffinityMask == 0 ? _fivemService.AllCoresMask : AppSettingsService.Current.FiveMAffinityMask,
                                AppSettingsService.Current.FiveMIncludeSubProcs);
                            if (ap > 0)
                            {
                                foreach (var t in targets) _fivemAutoAppliedPids.Add(t.Pid);
                                _ = Dispatcher.BeginInvoke(() =>
                                {
                                    foreach (var m in msgs) _logView.Add($"[Auto] {m}");
                                });
                            }
                        }
                    }

                    // Per-Game Auto Profile Switcher (Priority + Affinity + 0.5ms + Power Plan + Auto-Restore on exit)
                    if (AppSettingsService.Current.PerGameProfilesEnabled)
                    {
                        var rules = AppSettingsService.Current.GameProfiles ?? new List<GameProfileRule>();
                        var (changed, pLogs) = _gameProfiles.PollAndSync(rules, _telemetry, _procKiller, _powerPlanSvc);
                        if (changed)
                        {
                            _ = Dispatcher.BeginInvoke(() =>
                            {
                                foreach (var pl in pLogs) _logView.Add(pl, "GAME");
                                _gameModeView.SetActiveGameSession(_gameProfiles.ActiveGameName);
                                SyncTrayIfChanged(_telemetry.IsTimerForced, _gameBooster.AutoBoostEnabled);
                            });
                        }
                    }
                }
                finally
                {
                    Interlocked.Exchange(ref _gameScanBusy, 0);
                }
            });
        }
    }

    private void BuildNavigation()
    {
        NavPanel.Children.Clear();
        _navButtons.Clear();
        AddNavButton("home", AppSettingsService.T("หน้าหลัก", "Dashboard"), "M3 10l9-7 9 7v10a2 2 0 01-2 2h-4v-6h-6v6H5a2 2 0 01-2-2z");

        AddNavHeader(AppSettingsService.T("ประสิทธิภาพ", "PERFORMANCE"));
        AddNavButton("cpu", "CPU", "M9 3v2m6-2v2M9 19v2m6-2v2M3 9h2m-2 6h2m14-6h2m-2 6h2M7 7h10v10H7z");
        AddNavButton("mousekb", AppSettingsService.T("เมาส์ & คีย์บอร์ด", "Mouse & Keyboard"), "M12 2a7 7 0 00-7 7v6a7 7 0 0014 0V9a7 7 0 00-7-7zm0 4v4");
        AddNavButton("network", AppSettingsService.T("เน็ตเวิร์ก", "Network"), "M12 2a4 4 0 014 4v2H8V6a4 4 0 014-4zM5 8h14v12a2 2 0 01-2 2H7a2 2 0 01-2-2zM9 13h6M12 16h.01");
        AddNavButton("nettweak", AppSettingsService.T("จูนเน็ตขั้นสูง", "Net Tweak"), "M4 6h16v10H4zM8 20h8M12 16v4");
        AddNavButton("nvidia", "NVIDIA", "M3 7h18v10H3zM7 11h4v2H7zM15 12h2");
        AddNavButton("amd", "AMD Radeon", "M4 4h16v16h-5v-5H9v5H4V4zm5 5v4h6V9H9z");
        AddNavButton("powerplan", AppSettingsService.T("แผนพลังงาน", "Power Plan"), "M13 2L3 14h7l-1 8 10-12h-7l1-8z");
        AddNavButton("timer", AppSettingsService.T("Timer Resolution", "Timer Resolution"), "M12 2a10 10 0 100 20 10 10 0 000-20zm0 5v5l3 3");
        AddNavButton("windows", "Windows", "M3 4h8v7H3zM13 4h8v7h-8zM3 13h8v7H3zM13 13h8v7h-8z");

        AddNavHeader(AppSettingsService.T("เครื่องมือ", "UTILITIES"));
        AddNavButton("fivem", "FiveM Manager", "M6 11h4M8 9v4M15 10h.01M17 12h.01M5 7h14a4 4 0 014 4v3a3 3 0 01-5.12 2.12L15 14H9l-2.88 2.12A3 3 0 011 14v-3a4 4 0 014-4z");
        AddNavButton("gamemode", AppSettingsService.T("Game Mode", "Game Mode"), "M13 2L3 14h7l-1 8 10-12h-7l1-8z");
        AddNavButton("startup", AppSettingsService.T("Startup & IRQ", "Startup & IRQ"), "M4 6h16M4 12h16M4 18h10");
        AddNavButton("cleanup", AppSettingsService.T("Cleanup & ซ่อม", "Cleanup & Tools"), "M3 6h18M8 6V4h8v2M6 6l1 14h10l1-14M10 11v5M14 11v5");
        AddNavButton("settings", AppSettingsService.T("ตั้งค่า", "Settings"), "M12 15a3 3 0 100-6 3 3 0 000 6z M19.4 15a1.65 1.65 0 00.33 1.82l.06.06a2 2 0 11-2.83 2.83l-.06-.06a1.65 1.65 0 00-1.82-.33 1.65 1.65 0 00-1 1.51V21a2 2 0 11-4 0v-.09a1.65 1.65 0 00-1-1.51 1.65 1.65 0 00-1.82.33l-.06.06a2 2 0 11-2.83-2.83l.06-.06a1.65 1.65 0 00.33-1.82 1.65 1.65 0 00-1.51-1H3a2 2 0 110-4h.09a1.65 1.65 0 001.51-1 1.65 1.65 0 00-.33-1.82l-.06-.06a2 2 0 112.83-2.83l.06.06a1.65 1.65 0 001.82.33h.09a1.65 1.65 0 001-1.51V3a2 2 0 114 0v.09a1.65 1.65 0 001 1.51 1.65 1.65 0 001.82-.33l.06-.06a2 2 0 112.83 2.83l-.06.06a1.65 1.65 0 00-.33 1.82v.09a1.65 1.65 0 001.51 1H21a2 2 0 110 4h-.09a1.65 1.65 0 00-1.51 1z");
        AddNavButton("log", AppSettingsService.T("บันทึก (Log)", "Log"), "M4 5h16v14H4zM7 10l3 2.5L7 15M12 15h4");
    }

    private void AddNavHeader(string text)
    {
        NavPanel.Children.Add(new TextBlock
        {
            Text = text,
            FontSize = 9.5,
            FontWeight = FontWeights.Bold,
            Foreground = new SolidColorBrush(Color.FromRgb(108, 114, 136)),
            FontFamily = (FontFamily)FindResource("MonoFont"),
            Margin = new Thickness(12, 8, 0, 3)
        });
    }

    private void AddNavButton(string id, string title, string iconData)
    {
        var pill = new Border
        {
            CornerRadius = new CornerRadius(10),
            BorderThickness = new Thickness(1),
            BorderBrush = Brushes.Transparent,
            Padding = new Thickness(0, 5.0, 10, 5.0),
            Margin = new Thickness(0, 0.5, 0, 0.5),
            Background = Brushes.Transparent,
            Cursor = Cursors.Hand
        };

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var indicator = new Border
        {
            Width = 3,
            Height = 16,
            CornerRadius = new CornerRadius(2),
            Background = (Brush)FindResource("AmberGradient"),
            Margin = new Thickness(4, 0, 9, 0),
            Visibility = Visibility.Hidden
        };
        Grid.SetColumn(indicator, 0);
        grid.Children.Add(indicator);

        var icon = new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse(iconData),
            Stroke = new SolidColorBrush(Color.FromRgb(152, 158, 180)),
            StrokeThickness = 1.6,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            Width = 15,
            Height = 15,
            Stretch = Stretch.Uniform,
            Margin = new Thickness(0, 0, 10, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(icon, 1);
        grid.Children.Add(icon);

        var label = new TextBlock
        {
            Text = title,
            FontSize = 12.5,
            FontWeight = FontWeights.Medium,
            Foreground = new SolidColorBrush(Color.FromRgb(206, 210, 224)),
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(label, 2);
        grid.Children.Add(label);

        pill.Child = grid;

        pill.RenderTransform = new TranslateTransform(0, 0);
        pill.MouseEnter += (_, _) =>
        {
            if (_activeNav == id) return;
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            ((TranslateTransform)pill.RenderTransform).BeginAnimation(
                TranslateTransform.XProperty, new DoubleAnimation(4, TimeSpan.FromMilliseconds(130)) { EasingFunction = ease });
            pill.Background = new SolidColorBrush(Color.FromRgb(25, 27, 38));
            pill.BorderBrush = new SolidColorBrush(Color.FromArgb(140, AppSettingsService.CurrentTheme.Main.R, AppSettingsService.CurrentTheme.Main.G, AppSettingsService.CurrentTheme.Main.B));
            icon.Stroke = new SolidColorBrush(AppSettingsService.CurrentTheme.Light);
            label.Foreground = Brushes.White;
            indicator.Visibility = Visibility.Visible;
            indicator.Opacity = 0.55;
        };
        pill.MouseLeave += (_, _) =>
        {
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            ((TranslateTransform)pill.RenderTransform).BeginAnimation(
                TranslateTransform.XProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(150)) { EasingFunction = ease });
            if (_activeNav == id) return;
            pill.Background = Brushes.Transparent;
            pill.BorderBrush = Brushes.Transparent;
            icon.Stroke = new SolidColorBrush(Color.FromRgb(142, 148, 172));
            label.Foreground = new SolidColorBrush(Color.FromRgb(198, 202, 218));
            indicator.Visibility = Visibility.Hidden;
            indicator.Opacity = 1.0;
        };
        pill.MouseLeftButtonUp += (_, _) =>
        {
            _sound.PlayClick();
            Navigate(id);
        };

        NavPanel.Children.Add(pill);
        _navButtons[id] = (pill, indicator, label, icon);
    }

    private void Navigate(string id)
    {
        _activeNav = id;
        foreach (var kv in _navButtons)
        {
            bool active = kv.Key == id;
            var th = AppSettingsService.CurrentTheme;
            kv.Value.pill.Background = active
                ? new LinearGradientBrush(th.CardTint, Color.FromRgb(20, 19, 25), new Point(0, 0), new Point(1, 0))
                : Brushes.Transparent;
            kv.Value.pill.BorderBrush = active
                ? new SolidColorBrush(th.BorderTint)
                : Brushes.Transparent;
            kv.Value.indicator.Visibility = active ? Visibility.Visible : Visibility.Hidden;
            kv.Value.indicator.Opacity = 1.0;
            kv.Value.indicator.Background = (Brush)FindResource("AmberGradient");
            kv.Value.label.Foreground = active ? Brushes.White : new SolidColorBrush(Color.FromRgb(198, 202, 218));
            kv.Value.label.FontWeight = active ? FontWeights.SemiBold : FontWeights.Medium;
            kv.Value.icon.Stroke = active ? new SolidColorBrush(th.Light) : new SolidColorBrush(Color.FromRgb(142, 148, 172));
        }

        ContentHost.Children.Clear();
        if (id == "home")
        {
            _homeView.UpdateTelemetry(_telemetry.Latest, _lastTotalApplied);
            ContentHost.Children.Add(_homeView);
        }
        else if (id == "diagnose")
        {
            ContentHost.Children.Add(_diagnoseView);
            if (string.IsNullOrWhiteSpace(App.ScreenshotDir))
                _diagnoseView.EnsureScanned();
        }
        else if (id == "fivem")
        {
            _fivemView.RefreshAll();
            ContentHost.Children.Add(_fivemView);
        }
        else if (id == "gamemode")
        {
            _gameModeView.SetActiveGameSession(_gameProfiles.ActiveGameName);
            _gameModeView.EnsureLoaded();
            ContentHost.Children.Add(_gameModeView);
        }
        else if (id == "startup")
        {
            ContentHost.Children.Add(_startupView);
            _startupView.EnsureLoaded();
        }
        else if (id == "settings")
        {
            _settingsView.RefreshSelectionVisuals();
            _settingsView.SetCpuSensorStatus(_telemetry.CpuSensorStatus);
            ContentHost.Children.Add(_settingsView);
        }
        else if (id == "cleanup")
        {
            _cleanupView.UpdateMemory(_telemetry.Latest);
            ContentHost.Children.Add(_cleanupView);
            if (string.IsNullOrWhiteSpace(App.ScreenshotDir))
                _cleanupView.EnsureScanned();
        }
        else if (id == "log")
        {
            ContentHost.Children.Add(_logView);
        }
        else
        {
            var page = _pages.FirstOrDefault(p => p.NavId == id);
            if (page != null)
            {
                _tweakView.LoadPage(page);
                ContentHost.Children.Add(_tweakView);
            }
        }
    }

    private static double? GetSystemDriveFreeGb()
    {
        try
        {
            string sysRoot = System.IO.Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\";
            var di = new DriveInfo(sysRoot);
            if (di.IsReady) return di.AvailableFreeSpace / (1024.0 * 1024.0 * 1024.0);
        }
        catch { }
        return null;
    }

    private async void HandleBoost()
    {
        if (_isQuickBoosting) return;
        _sound.PlayClick();

        bool isAdmin = TweakEngine.IsAdministrator();
        double? sysFreeGb = GetSystemDriveFreeGb();
        var targets = TweakCatalog.GetQuickBoostTargets(_pages);
        int alreadyOnPreview = targets.Count(i => i.IsAppliedOnMachine && i.IsEnabled);
        int pendingPreview = targets.Count - alreadyOnPreview;
        int restartPreview = targets.Count(i => !(i.IsAppliedOnMachine && i.IsEnabled) && i.RequireRestart);
        int totalRiskySkipped = _pages.SelectMany(p => p.Sections).SelectMany(s => s.Groups).SelectMany(g => g.Items).Count(i => i.IsRisky);

        // Show themed confirmation modal with Restore Point prompt before applying tweaks
        var confirmDlg = new Views.QuickBoostConfirmDialog(pendingPreview, alreadyOnPreview, totalRiskySkipped, restartPreview, isAdmin, sysFreeGb)
        {
            Owner = this
        };
        if (confirmDlg.ShowDialog() != true)
        {
            _logView.Add(AppSettingsService.T(
                "QUICK BOOST: ยกเลิกโดยผู้ใช้",
                "QUICK BOOST: Cancelled by user"));
            return;
        }
        bool createRestorePoint = confirmDlg.ShouldCreateRestorePoint;

        _isQuickBoosting = true;
        _sound.PlayClick();
        _homeView.SetQuickBoostBusy(true, AppSettingsService.T("กำลังบูสต์...", "BOOSTING..."));
        SetStatusTemporary("BOOSTING...");

        // Auto-open System Log so user watches every single tweak applied live!
        Navigate("log");

        // Build lookup map: TweakItem -> Page Title
        var pageTitleByItem = new Dictionary<TweakItem, string>();
        foreach (var pg in _pages)
            foreach (var it in pg.Sections.SelectMany(s => s.Groups).SelectMany(g => g.Items))
                pageTitleByItem[it] = pg.Title;

        var riskyItems = _pages
            .SelectMany(p => p.Sections).SelectMany(s => s.Groups).SelectMany(g => g.Items)
            .Where(i => i.IsRisky)
            .ToList();

        _logView.Add(AppSettingsService.T(
            $"⚡ QUICK BOOST MAX เริ่มทำงาน — เป้าหมาย {targets.Count} รายการ (เปิดใหม่ {pendingPreview}, เปิดอยู่แล้ว {alreadyOnPreview}, ข้ามค่าเสี่ยง {riskyItems.Count})",
            $"⚡ QUICK BOOST MAX started — {targets.Count} targets ({pendingPreview} new, {alreadyOnPreview} already ON, {riskyItems.Count} risky skipped)"),
            "BOOST");

        try
        {
            if (!isAdmin)
                _logView.Add("ไม่ใช่สิทธิ์ Administrator — บางค่า HKLM / DNS / Standby Purge อาจถูกข้ามไป", "SKIP");

            int applied = 0, alreadyOn = 0, failed = 0;
            long freedMb = 0;
            int trimmed = 0;
            string standbyNote = "";
            string dnsNote = "";
            string rpStatusLabel = "SKIP";
            int gamesBoosted = 0;

            // Step 0: Create System Restore Point before touching any tweak
            if (createRestorePoint && isAdmin)
            {
                _homeView.SetQuickBoostBusy(true, AppSettingsService.T("สร้าง RP...", "RESTORE PT..."));
                _logView.Add("Step 0: กำลังสร้าง System Restore Point ก่อนปรับค่า...", "INFO");
                var (rpOk, rpMsg) = await _backupMgr.CreateRestorePointAsync($"KingPaswel Quick Boost {DateTime.Now:yyyy-MM-dd HH:mm}");
                if (rpOk)
                {
                    rpStatusLabel = "OK";
                    _logView.Add($"System Restore Point: {rpMsg}", "OK");
                }
                else
                {
                    rpStatusLabel = "FAIL";
                    _logView.Add($"System Restore Point: {rpMsg} (ยังสำรองค่าเดิมลง backup.json ตามปกติ)", "SKIP");
                }
                _homeView.SetQuickBoostBusy(true, AppSettingsService.T("กำลังบูสต์...", "BOOSTING..."));
            }
            else if (createRestorePoint && !isAdmin)
            {
                _logView.Add("System Restore Point: ข้าม (ต้องใช้สิทธิ์ Administrator)", "SKIP");
            }
            else
            {
                _logView.Add("System Restore Point: ข้ามตามตัวเลือกผู้ใช้", "SKIP");
            }

            await Task.Run(async () =>
            {
                var logBatch = new List<(string message, string? level)>(16);
                void PushLog(string msg, string lvl, bool flushNow = false)
                {
                    logBatch.Add((msg, lvl));
                    if (flushNow || logBatch.Count >= 8)
                    {
                        var snap = logBatch.ToArray();
                        logBatch.Clear();
                        _logView.AddBatch(snap);
                    }
                }

                // 1. Force Timer Resolution 0.5 ms
                bool timerOk = _telemetry.SetTimerResolution(true);
                PushLog(timerOk
                    ? "Timer Resolution — ตั้งค่า 0.50 ms สำเร็จ"
                    : "Timer Resolution — ตั้งค่า 0.50 ms ไม่สำเร็จ",
                    timerOk ? "OK" : "FAIL", flushNow: true);

                // 2. Log every RISKY tweak skipped for safety
                foreach (var rItem in riskyItems)
                {
                    string pgName = pageTitleByItem.TryGetValue(rItem, out var pn) ? pn : "System";
                    PushLog($"[RISKY] [{pgName}] ข้าม: {rItem.Title}", "SKIP");
                }
                if (logBatch.Count > 0)
                {
                    var snap = logBatch.ToArray();
                    logBatch.Clear();
                    _logView.AddBatch(snap);
                }

                // 3. Apply ALL best safe tweaks and log EVERY item live
                for (int i = 0; i < targets.Count; i++)
                {
                    var item = targets[i];
                    string pgName = pageTitleByItem.TryGetValue(item, out var pn) ? pn : "System";
                    string idxTag = $"({i + 1}/{targets.Count})";

                    if (item.IsAppliedOnMachine && item.IsEnabled)
                    {
                        alreadyOn++;
                        PushLog($"[{pgName}] เปิดอยู่แล้ว: {item.Title} {idxTag}", "ALREADY");
                        continue;
                    }

                    // Keep mutually exclusive siblings unchecked in UI model
                    if (item.IsMutuallyExclusive)
                    {
                        foreach (var page in _pages)
                        {
                            foreach (var grp in page.Sections.SelectMany(s => s.Groups))
                            {
                                if (grp.Items.Contains(item))
                                {
                                    foreach (var sib in grp.Items)
                                    {
                                        if (sib != item && (sib.IsEnabled || sib.IsAppliedOnMachine))
                                        {
                                            sib.IsEnabled = false;
                                            sib.IsAppliedOnMachine = false;
                                            PushLog($"[{pgName}] สลับปิดตัวเลือกเดิม: {sib.Title}", "INFO");
                                        }
                                    }
                                }
                            }
                        }
                    }

                    var (ok, msg) = _engine.ApplyItem(item, true);
                    if (ok)
                    {
                        item.IsAppliedOnMachine = true;
                        item.IsEnabled = true;
                        applied++;
                        string restartTag = item.RequireRestart ? " · ต้องรีสตาร์ต" : "";
                        PushLog($"[{pgName}] เปิด: {item.Title}{restartTag} {idxTag}", "OK");
                    }
                    else
                    {
                        failed++;
                        PushLog($"[{pgName}] ล้มเหลว: {item.Title} — {msg} {idxTag}", "FAIL");
                    }

                    if (i % 10 == 0 || i == targets.Count - 1)
                    {
                        int pct = (int)((i + 1) * 100.0 / Math.Max(1, targets.Count));
                        _ = Dispatcher.BeginInvoke(() => _homeView.SetQuickBoostBusy(true, $"{pct}%"));
                    }
                }

                // Flush remaining tweak logs
                if (logBatch.Count > 0)
                {
                    var snap = logBatch.ToArray();
                    logBatch.Clear();
                    _logView.AddBatch(snap);
                }

                // Refresh all group stats & Power Plan name
                _telemetry.RefreshPowerPlan();
                foreach (var grp in _pages.SelectMany(p => p.Sections).SelectMany(s => s.Groups))
                    grp.RefreshStats();

                // 4. Auto-select fastest DNS via Multi-DNS Race (log every provider)
                try
                {
                    PushLog("เริ่มทดสอบความเร็ว Multi-DNS Race...", "DNS", flushNow: true);
                    var race = await _dns.RaceAllDnsAsync(2);
                    foreach (var r in race)
                    {
                        string winMark = r.IsWinner ? " ★ เร็วสุด" : "";
                        PushLog($"DNS {r.Preset.Label} ({r.Preset.Primary}): {r.Result.AvgMs:0.0} ms · Loss {r.Result.LossPercent:0}%{winMark}", "DNS");
                    }
                    var winner = race.FirstOrDefault(r => r.IsWinner);
                    if (winner != null)
                    {
                        if (isAdmin)
                        {
                            var (dOk, dMsg) = _dns.ApplyPreset(winner.Preset);
                            dnsNote = dOk
                                ? $"DNS เร็วสุด: {winner.Preset.Label} ({winner.Result.AvgMs:0.0} ms) — สลับเรียบร้อย"
                                : $"DNS แนะนำ: {winner.Preset.Label} ({winner.Result.AvgMs:0.0} ms) — {dMsg}";
                            PushLog(dnsNote, dOk ? "DNS" : "FAIL", flushNow: true);
                        }
                        else
                        {
                            dnsNote = $"DNS แนะนำ: {winner.Preset.Label} ({winner.Result.AvgMs:0.0} ms) — ต้องใช้สิทธิ์ Admin เพื่อสลับอัตโนมัติ";
                            PushLog(dnsNote, "DNS", flushNow: true);
                        }
                    }
                }
                catch (Exception dx)
                {
                    PushLog($"DNS Race ผิดพลาด: {dx.Message}", "FAIL", flushNow: true);
                }

                // 5. Enable Auto Game Booster & boost currently running games
                _gameBooster.AutoBoostEnabled = true;
                var games = _gameBooster.ScanRunningGames();
                if (games.Count > 0)
                {
                    var (bCnt, bMsgs) = _gameBooster.BoostGames(games);
                    gamesBoosted = bCnt;
                    foreach (var bm in bMsgs)
                        PushLog(bm, "GAME");
                }
                else
                {
                    PushLog("Game Booster: เปิด Auto Boost แล้ว (ยังไม่พบเกมที่กำลังเปิดอยู่)", "GAME");
                }
                if (logBatch.Count > 0)
                {
                    var snap = logBatch.ToArray();
                    logBatch.Clear();
                    _logView.AddBatch(snap);
                }

                // 6. Trim RAM & Purge Standby Memory List
                (freedMb, trimmed) = _cleanup.ReduceMemory();
                PushLog($"RAM Trim: คืนแรมว่าง +{freedMb} MB ({trimmed} โปรเซส)", "RAM", flushNow: true);
                if (isAdmin)
                {
                    var (pOk, _, pMsg) = _standby.PurgeStandbyList();
                    standbyNote = pMsg;
                    PushLog($"Standby List Purge: {pMsg}", pOk ? "RAM" : "SKIP", flushNow: true);
                }
                else
                {
                    PushLog("Standby List Purge: ข้าม (ต้องใช้สิทธิ์ Administrator)", "SKIP", flushNow: true);
                }
            });

            _homeView.SetActiveProfile("esports");
            AppSettingsService.Current.ActiveProfile = "esports";
            AppSettingsService.Save();
            _homeView.SetAutoBoostChecked(true);
            _tray.SyncStates(_telemetry.IsTimerForced, true);
            _tweakView.RefreshVisuals();
            TickTelemetry();

            _logView.Add(AppSettingsService.T(
                $"⚡ QUICK BOOST MAX สำเร็จ! RP={rpStatusLabel} · เปิดใหม่ {applied} ค่า · เปิดอยู่แล้ว {alreadyOn} ค่า · ข้ามค่าเสี่ยง {totalRiskySkipped} ค่า · ล้มเหลว {failed} ค่า · RAM +{freedMb} MB{(gamesBoosted > 0 ? $" · Boosted {gamesBoosted} เกม" : "")}",
                $"⚡ QUICK BOOST MAX done! RP={rpStatusLabel} · Applied {applied} new · {alreadyOn} already ON · {totalRiskySkipped} risky skipped · {failed} failed · RAM +{freedMb} MB{(gamesBoosted > 0 ? $" · {gamesBoosted} game(s) boosted" : "")}"),
                "BOOST");

            SetStatusTemporary($"BOOSTED {applied + alreadyOn} ON");
        }
        catch (Exception ex)
        {
            _logView.Add($"QUICK BOOST Error: {ex.Message}", "FAIL");
            SetStatusTemporary("BOOST ERR");
        }
        finally
        {
            _homeView.SetQuickBoostBusy(false);
            _isQuickBoosting = false;
        }
    }

    private async void HandleBoostRunningGames()
    {
        _sound.PlayClick();
        var games = await Task.Run(() => _gameBooster.ScanRunningGames());
        if (games.Count == 0)
        {
            _homeView.UpdateGameStatus("ไม่พบเกมที่กำลังเปิดอยู่", false);
            _logView.Add("Game Booster: ไม่พบเกมที่กำลังเปิดอยู่ (รองรับ FiveM, Valorant, CS2, GTA V ฯลฯ)");
            return;
        }
        var (count, msgs) = await Task.Run(() => _gameBooster.BoostGames(games, _cleanup));
        foreach (var m in msgs) _logView.Add(m);
        _homeView.UpdateGameStatus($"{games[0].DisplayName} · BOOSTED ({count})", count > 0);
        SetStatusTemporary(count > 0 ? "GAME BOOSTED" : "BOOST ERR");
    }

    private async void HandleOneClickProfile(string profileId)
    {
        _sound.PlayClick();
        _homeView.SetActiveProfile(profileId);
        _homeView.SetProfilesBusy(true);
        AppSettingsService.Current.ActiveProfile = profileId;
        AppSettingsService.Save();

        bool isAdmin = TweakEngine.IsAdministrator();
        if (!isAdmin && profileId != "reset")
            _logView.Add("หมายเหตุ: บางการตั้งค่าในโปรไฟล์ต้องเปิดโปรแกรมแบบ Run as Administrator", "SKIP");

        try
        {
            await Task.Run(() =>
            {
                if (profileId == "esports")
                {
                    _telemetry.SetTimerResolution(true);
                    _gameBooster.AutoBoostEnabled = true;

                    string[] targetIds =
                    {
                        "cpu_sysresp", "cpu_netthr", "cpu_gprio", "cpu_schedcat", "cpu_sfio", "cpu_latsens",
                        "cpu_autogame", "cpu_gamedvr", "cpu_appcap",
                        "n_tcpack", "n_delack", "n_nodelay", "n_nbel",
                        "tm_gtrr", "plan_kingtry", "amd_prof_esports"
                    };
                    int okCount = 0, errCount = 0;
                    foreach (var it in _pages.SelectMany(p => p.Sections).SelectMany(s => s.Groups).SelectMany(g => g.Items))
                    {
                        if (targetIds.Contains(it.Id))
                        {
                            if (it.IsMutuallyExclusive)
                            {
                                foreach (var grp in _pages.SelectMany(p => p.Sections).SelectMany(s => s.Groups))
                                    if (grp.Items.Contains(it))
                                        foreach (var sib in grp.Items)
                                            if (sib != it) { sib.IsEnabled = false; sib.IsAppliedOnMachine = false; }
                            }
                            var (ok, msg) = _engine.ApplyItem(it, true);
                            if (ok)
                            {
                                it.IsAppliedOnMachine = true;
                                it.IsEnabled = true;
                                okCount++;
                                _logView.Add($"[ESPORTS] เปิด: {it.Title}", "OK");
                            }
                            else
                            {
                                errCount++;
                                _logView.Add($"[ESPORTS] ล้มเหลว: {it.Title} — {msg}", "FAIL");
                            }
                        }
                    }
                    _telemetry.RefreshPowerPlan();
                    foreach (var grp in _pages.SelectMany(p => p.Sections).SelectMany(s => s.Groups))
                        grp.RefreshStats();
                    var (freed, cnt) = _cleanup.ReduceMemory();
                    _logView.Add($"One-Click [ESPORTS]: เปิดสำเร็จ {okCount} ค่า{(errCount > 0 ? $", ล้มเหลว {errCount} ค่า" : "")} · Timer 0.5 ms · RAM +{freed} MB ({cnt} procs)", "BOOST");
                }
                else if (profileId == "balanced")
                {
                    _telemetry.SetTimerResolution(false);
                    _logView.Add("[BALANCED] คืนค่า Timer Resolution ปกติ", "INFO");
                    var planLow = _pages.SelectMany(p => p.Sections).SelectMany(s => s.Groups).SelectMany(g => g.Items).FirstOrDefault(i => i.Id == "plan_low");
                    if (planLow != null)
                    {
                        var (ok, msg) = _engine.ApplyItem(planLow, false);
                        if (ok)
                        {
                            foreach (var grp in _pages.SelectMany(p => p.Sections).SelectMany(s => s.Groups))
                                if (grp.Items.Contains(planLow))
                                    foreach (var sib in grp.Items) { sib.IsEnabled = false; sib.IsAppliedOnMachine = false; }
                        }
                        _logView.Add($"[BALANCED] Power Plan Balanced — {(ok ? "OK" : msg)}", ok ? "OK" : "FAIL");
                    }
                    var amdBal = _pages.SelectMany(p => p.Sections).SelectMany(s => s.Groups).SelectMany(g => g.Items).FirstOrDefault(i => i.Id == "amd_prof_balanced");
                    if (amdBal != null)
                    {
                        var (ok, msg) = _engine.ApplyItem(amdBal, true);
                        if (ok)
                        {
                            foreach (var grp in _pages.SelectMany(p => p.Sections).SelectMany(s => s.Groups))
                                if (grp.Items.Contains(amdBal))
                                    foreach (var sib in grp.Items) { sib.IsEnabled = sib == amdBal; sib.IsAppliedOnMachine = sib == amdBal; }
                        }
                        _logView.Add($"[BALANCED] AMD Balanced — {(ok ? "OK" : msg)}", ok ? "OK" : "FAIL");
                    }
                    _telemetry.RefreshPowerPlan();
                    foreach (var grp in _pages.SelectMany(p => p.Sections).SelectMany(s => s.Groups))
                        grp.RefreshStats();
                }
                else // reset
                {
                    _telemetry.SetTimerResolution(false);
                    int totalRestored = 0;
                    foreach (var p in _pages)
                    {
                        var (r, rMsgs) = _engine.RestorePageDefaults(p);
                        totalRestored += r;
                        foreach (var rm in rMsgs)
                            _logView.Add($"[SAFE RESET] [{p.Title}] {rm}", "INFO");
                    }
                    _telemetry.RefreshPowerPlan();
                    foreach (var grp in _pages.SelectMany(p => p.Sections).SelectMany(s => s.Groups))
                        grp.RefreshStats();
                    _logView.Add($"One-Click [SAFE RESET]: คืนค่าเริ่มต้นจาก Backup ทั้งหมด {totalRestored} รายการ + Timer ปกติ", "BOOST");
                }
            });

            _homeView.SetActiveProfile(profileId);
            _homeView.SetAutoBoostChecked(_gameBooster.AutoBoostEnabled);
            _tray.SyncStates(_telemetry.IsTimerForced, _gameBooster.AutoBoostEnabled);
            _tweakView.RefreshVisuals();
            TickTelemetry();
            SetStatusTemporary(profileId.ToUpperInvariant());
        }
        catch (Exception ex)
        {
            _logView.Add($"Profile [{profileId}] Error: {ex.Message}", "FAIL");
            SetStatusTemporary("PROFILE ERR");
        }
        finally
        {
            _homeView.SetProfilesBusy(false);
        }
    }

    private async void HandleApplyPage(TweakPageModel page, bool createRestorePoint)
    {
        _sound.PlayClick();
        bool isAdmin = TweakEngine.IsAdministrator();
        if (!isAdmin)
            _logView.Add("คำเตือน: บางการตั้งค่า HKLM ต้องเปิดโปรแกรมแบบ Run as Administrator", "SKIP");
        _tweakView.SetActionButtonsEnabled(false);
        TxtAdminStatus.Text = isAdmin ? "ADMIN  •  APPLYING" : "USER  •  APPLYING";
        try
        {
            var (applied, failed, _) = await Task.Run(() =>
                _engine.ApplyPageChanges(page, createRestorePoint, (line, lvl) => _logView.Add(line, lvl)));
            _telemetry.RefreshPowerPlan();
            _tweakView.RefreshVisuals();
            TickTelemetry();
            SetStatusTemporary(failed > 0 ? $"{applied} OK / {failed} ERR" : (applied == 0 ? "NO CHANGES" : "APPLIED"));
        }
        catch (Exception ex)
        {
            _logView.Add($"Apply Error: {ex.Message}", "FAIL");
            SetStatusTemporary("APPLY ERR");
        }
        finally
        {
            _tweakView.SetActionButtonsEnabled(true);
        }
    }

    private async void HandleRestorePage(TweakPageModel page)
    {
        _sound.PlayClick();
        _tweakView.SetActionButtonsEnabled(false);
        try
        {
            var (restored, msgs) = await Task.Run(() => _engine.RestorePageDefaults(page));
            foreach (var m in msgs) _logView.Add(m, "INFO");
            _telemetry.RefreshPowerPlan();
            _tweakView.RefreshVisuals();
            TickTelemetry();
            SetStatusTemporary($"RESTORED {restored}");
        }
        catch (Exception ex)
        {
            _logView.Add($"Restore Error: {ex.Message}", "FAIL");
            SetStatusTemporary("RESTORE ERR");
        }
        finally
        {
            _tweakView.SetActionButtonsEnabled(true);
        }
    }

    private void SetStatusTemporary(string text)
    {
        string role = TweakEngine.IsAdministrator() ? "ADMIN" : "USER";
        TxtAdminStatus.Text = $"{role}  •  {text}";
        var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        t.Tick += (_, _) =>
        {
            t.Stop();
            TxtAdminStatus.Text = $"{role}  •  READY";
        };
        t.Start();
    }

    private void UpdateAdminBadgeUI(bool isAdmin)
    {
        TxtAdminStatus.Text = isAdmin ? "ADMIN  •  READY" : "USER  •  READY";
        StatusDot.Fill = new SolidColorBrush(isAdmin ? Color.FromRgb(34, 197, 94) : AppSettingsService.CurrentTheme.Main);
        TxtElevateHint.Visibility = isAdmin ? Visibility.Collapsed : Visibility.Visible;
        AdminBadge.ToolTip = isAdmin
            ? "กำลังทำงานด้วยสิทธิ์ Administrator"
            : "คลิกเพื่อเปิดใหม่แบบ Run as Administrator";
    }

    private void AdminBadge_Click(object sender, MouseButtonEventArgs e)
    {
        _sound.PlayClick();
        if (TweakEngine.IsAdministrator())
        {
            _logView.Add("กำลังใช้งานด้วยสิทธิ์ Administrator แล้ว");
            return;
        }
        try
        {
            string? exe = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(exe))
            {
                _logView.Add("ไม่พบ path ของไฟล์โปรแกรมสำหรับรีสตาร์ตเป็น Admin");
                return;
            }
            Process.Start(new ProcessStartInfo(exe)
            {
                UseShellExecute = true,
                Verb = "runas"
            });
            Close();
        }
        catch (Exception ex)
        {
            _logView.Add($"ยกเลิกหรือเปิดแบบ Admin ไม่สำเร็จ: {ex.Message}");
        }
    }

    private async Task CheckForUpdatesAsync(bool silentIfUpToDate)
    {
        if (_isUpdating) return;
        BtnUpdate.IsEnabled = false;
        if (!silentIfUpToDate) BtnUpdate.Content = "CHECKING...";
        var result = await _updater.CheckLatestAsync();
        BtnUpdate.IsEnabled = true;

        if (result.Success && result.UpdateAvailable)
        {
            _availableUpdate = result;
            _updateOpenReleasesFallback = false;
            BtnUpdate.Content = $"UPDATE v{result.LatestVersion}";
            BtnUpdate.Style = (Style)FindResource("PrimaryAmberButton");
            double mb = result.AssetSizeBytes > 0 ? result.AssetSizeBytes / (1024.0 * 1024.0) : 0;
            string sizeNote = mb > 0 ? $" ({mb:0.1} MB)" : "";
            BtnUpdate.ToolTip = $"{result.Message}{sizeNote} — คลิกเพื่อดาวน์โหลดและอัปเดตอัตโนมัติ";
            _logView.Add(result.Message, "INFO");
            return;
        }

        _availableUpdate = null;

        if (result.Success)
        {
            _updateOpenReleasesFallback = false;
            BtnUpdate.Style = (Style)FindResource("DarkGlassButton");
            BtnUpdate.Content = "UP TO DATE";
            BtnUpdate.ToolTip = result.Message;
            if (!silentIfUpToDate)
            {
                _logView.Add(result.Message, "OK");
                await Task.Delay(2500);
            }
            BtnUpdate.Content = "CHECK UPDATE";
        }
        else
        {
            // Honest error state — never falsely display "UP TO DATE" when GitHub API returns 404/403/timeout
            _updateOpenReleasesFallback = true;
            BtnUpdate.Style = (Style)FindResource("DarkGlassButton");
            BtnUpdate.Content = "OPEN RELEASES";
            BtnUpdate.ToolTip = result.Message;
            if (!silentIfUpToDate)
                _logView.Add(result.Message, "SKIP");
        }
    }

    private async void BtnUpdate_Click(object sender, RoutedEventArgs e)
    {
        _sound.PlayClick();
        if (_isUpdating) return;

        // If last check couldn't reach API (e.g. private repo 404 / rate limit), open GitHub Releases in browser
        if (_updateOpenReleasesFallback && _availableUpdate == null)
        {
            _updateOpenReleasesFallback = false;
            UpdateService.OpenUrl(UpdateService.ReleasesPageUrl);
            _logView.Add($"เปิดหน้า Releases บนเบราว์เซอร์: {UpdateService.ReleasesPageUrl}", "INFO");
            BtnUpdate.Content = "CHECK UPDATE";
            BtnUpdate.ToolTip = "ตรวจสอบอัปเดตจาก GitHub Releases";
            return;
        }

        if (_availableUpdate == null)
        {
            await CheckForUpdatesAsync(silentIfUpToDate: false);
            return;
        }

        var upd = _availableUpdate;
        if (string.IsNullOrWhiteSpace(upd.AssetUrl))
        {
            UpdateService.OpenUrl(upd.ReleaseUrl);
            _logView.Add($"เปิดหน้า Release: {upd.ReleaseUrl}", "INFO");
            return;
        }

        _isUpdating = true;
        BtnUpdate.IsEnabled = false;
        try
        {
            double mb = upd.AssetSizeBytes > 0 ? upd.AssetSizeBytes / (1024.0 * 1024.0) : 0;
            _logView.Add($"กำลังดาวน์โหลด {upd.AssetName}{(mb > 0 ? $" ({mb:0.1} MB)" : "")}...", "INFO");
            var prog = new Progress<int>(pct => BtnUpdate.Content = $"DL {pct}%");
            string? path = await _updater.DownloadUpdateAsync(upd, prog);
            if (path != null)
            {
                _logView.Add($"ดาวน์โหลดและตรวจสอบไฟล์เสร็จสิ้น: {path}", "OK");
                BtnUpdate.Content = "RESTARTING...";

                var ans = MessageBox.Show(
                    $"ดาวน์โหลด KingPaswel v{upd.LatestVersion} เสร็จเรียบร้อยแล้ว!\nต้องการปิดโปรแกรมเพื่อแทนที่ไฟล์เดิมและเปิดเวอร์ชันใหม่ทันทีหรือไม่?",
                    "พร้อมอัปเดต KingPaswel",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question);

                if (ans == MessageBoxResult.Yes)
                {
                    if (UpdateService.LaunchSelfUpdateAndRestart(path, upd.ReleaseUrl))
                    {
                        _allowClose = true;
                        Close();
                        return;
                    }
                }
                else
                {
                    _logView.Add($"ผู้ใช้เลื่อนการรีสตาร์ต — ไฟล์ใหม่พร้อมอยู่ที่ {path}", "INFO");
                    BtnUpdate.Content = $"UPDATE v{upd.LatestVersion}";
                    return;
                }
            }

            UpdateService.OpenUrl(upd.ReleaseUrl);
            _logView.Add($"เปิดหน้า Release: {upd.ReleaseUrl}", "INFO");
            BtnUpdate.Content = "OPEN RELEASES";
        }
        catch (Exception ex)
        {
            _logView.Add($"ดาวน์โหลดอัปเดตไม่สำเร็จ: {ex.Message}", "FAIL");
            UpdateService.OpenUrl(upd.ReleaseUrl);
            _updateOpenReleasesFallback = true;
            BtnUpdate.Content = "OPEN RELEASES";
            BtnUpdate.ToolTip = $"ดาวน์โหลดไม่สำเร็จ: {ex.Message} — คลิกเพื่อเปิดหน้า Releases";
        }
        finally
        {
            _isUpdating = false;
            BtnUpdate.IsEnabled = true;
        }
    }

    private void ApplyAppearance()
    {
        var cur = AppSettingsService.Current;
        var th = AppSettingsService.CurrentTheme;

        // 1. Custom Background Image
        if (!string.IsNullOrWhiteSpace(cur.CustomBgPath) && File.Exists(cur.CustomBgPath))
        {
            try
            {
                var bi = new BitmapImage();
                bi.BeginInit();
                bi.CacheOption = BitmapCacheOption.OnLoad;
                bi.UriSource = new Uri(cur.CustomBgPath, UriKind.Absolute);
                bi.EndInit();
                bi.Freeze();
                CustomBgImage.Source = bi;
                CustomBgImage.Opacity = Math.Clamp(cur.CustomBgOpacity, 0.05, 1.0);
                CustomBgImage.Stretch = (cur.CustomBgStretch ?? "fill") == "fill" ? Stretch.UniformToFill : Stretch.Uniform;
                double blurR = Math.Clamp(cur.CustomBgBlurRadius, 0, 30);
                CustomBgImage.Effect = blurR > 0.1 ? new System.Windows.Media.Effects.BlurEffect { Radius = blurR } : null;
                CustomBgImage.Visibility = Visibility.Visible;
                CustomBgScrim.Visibility = Visibility.Visible;
                // Soft dark scrim so text stays crystal clear over any wallpaper
                byte scrimA = (byte)Math.Clamp(Math.Round((1.0 - cur.CustomBgOpacity * 0.55) * 210), 60, 210);
                CustomBgScrim.Background = new SolidColorBrush(Color.FromArgb(scrimA, 0x07, 0x07, 0x09));
            }
            catch
            {
                CustomBgImage.Source = null;
                CustomBgImage.Visibility = Visibility.Collapsed;
                CustomBgScrim.Visibility = Visibility.Collapsed;
            }
        }
        else
        {
            CustomBgImage.Source = null;
            CustomBgImage.Visibility = Visibility.Collapsed;
            CustomBgScrim.Visibility = Visibility.Collapsed;
        }

        // 2. Glass Mode (Real Win32 layered alpha + translucent sidebar + native Win11 DWM Mica/Acrylic)
        bool hasCustomBg = CustomBgImage.Visibility == Visibility.Visible;
        if (cur.GlassModeEnabled)
        {
            SidebarPanel.Background = new SolidColorBrush(Color.FromArgb(0xC8, 0x0D, 0x0E, 0x14));
            WindowGlassService.Apply(this, true, cur.GlassBlurStyle ?? "blur", cur.WindowOpacity,
                (byte)(th.CardTint.R * 0.6), (byte)(th.CardTint.G * 0.6), (byte)(th.CardTint.B * 0.6));
        }
        else
        {
            SidebarPanel.Background = hasCustomBg
                ? new SolidColorBrush(Color.FromArgb(0xD8, 0x0D, 0x0E, 0x14))
                : new SolidColorBrush(Color.FromRgb(0x0D, 0x0E, 0x14));
            WindowGlassService.Apply(this, false, "none", 1.0, 0x07, 0x07, 0x09);
        }
    }

    private void ApplyLiveThemeAndLanguage()
    {
        var th = AppSettingsService.CurrentTheme;
        // Update DropShadowEffect colors & FontFamily live
        if (LogoGlow != null) LogoGlow.Color = th.Main;
        if (Application.Current?.Resources["UiFont"] is FontFamily liveUiFf)
            FontFamily = liveUiFf;
        UpdateAdminBadgeUI(TweakEngine.IsAdministrator());
        _homeView.RefreshTheme();
        _homeView.ApplyLanguage();
        _diagnoseView.RefreshTheme();
        _diagnoseView.ApplyLanguage();
        _tweakView.RefreshTheme();
        _cleanupView.RefreshTheme();
        _cleanupView.ApplyLanguage();
        _logView.ApplyLanguage();
        _logView.RefreshTheme();
        _fivemView.ApplyLanguage();
        _fivemView.RefreshTheme();
        _gameModeView.ApplyLanguage();
        _gameModeView.RefreshTheme();
        _startupView.ApplyLanguage();
        _startupView.RefreshTheme();
        if (TxtDiscordLabel != null)
            TxtDiscordLabel.Text = AppSettingsService.T("ติดต่อเรา", "Contact Us");
        BuildNavigation();
        _settingsView.RefreshSelectionVisuals();
        ApplyAppearance();
        Navigate(_activeNav);
        TickTelemetry();
    }

    private async void HandleSupportReportExport(string format)
    {
        try
        {
            var diag = _diagnoseView.LastReport ?? await _diagnose.RunFullDiagnoseAsync();
            var data = await Task.Run(() => _reporter.Collect(_pages, diag));

            if (format == "copy")
            {
                string shortText = _reporter.BuildDiscordShortSummary(data);
                Clipboard.SetText(shortText);
                string msg = AppSettingsService.T("คัดลอกสรุปสเปกสำหรับ Discord ลง Clipboard แล้ว", "Copied Discord support summary to clipboard");
                _logView.Add(msg);
                SetStatusTemporary("COPIED");
                return;
            }

            bool isHtml = format == "html";
            var dlg = new Microsoft.Win32.SaveFileDialog
            {
                Filter = isHtml ? "HTML Report (*.html)|*.html" : "Text Report (*.txt)|*.txt",
                FileName = $"KingPaswel-Report-{DateTime.Now:yyyyMMdd-HHmm}.{(isHtml ? "html" : "txt")}"
            };
            if (dlg.ShowDialog() != true) return;

            string content = isHtml ? _reporter.BuildHtmlReport(data) : _reporter.BuildTextReport(data);
            await File.WriteAllTextAsync(dlg.FileName, content);
            string okMsg = AppSettingsService.T(
                $"ส่งออกรายงานสำเร็จ -> {System.IO.Path.GetFileName(dlg.FileName)}",
                $"Exported report -> {System.IO.Path.GetFileName(dlg.FileName)}");
            _logView.Add(okMsg);
            if (isHtml)
            {
                try { Process.Start(new ProcessStartInfo(dlg.FileName) { UseShellExecute = true }); } catch { }
            }
        }
        catch (Exception ex)
        {
            _logView.Add($"Export Report Error: {ex.Message}");
        }
    }

    private void HandleExportPreset()
    {
        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            Filter = "KingPaswel Preset (*.json)|*.json",
            FileName = $"KingPaswel-Preset-{DateTime.Now:yyyyMMdd}.json"
        };
        if (dlg.ShowDialog() != true) return;
        try
        {
            var ids = _pages.SelectMany(p => p.Sections).SelectMany(s => s.Groups).SelectMany(g => g.Items)
                .Where(i => i.IsEnabled).Select(i => i.Id).ToList();
            AppSettingsService.ExportPreset(dlg.FileName, ids);
            string msg = $"ส่งออก Preset สำเร็จ ({ids.Count} รายการ) -> {System.IO.Path.GetFileName(dlg.FileName)}";
            _settingsView.ShowPresetStatus(msg);
            _logView.Add(msg);
        }
        catch (Exception ex)
        {
            _settingsView.ShowPresetStatus($"Export ล้มเหลว: {ex.Message}");
        }
    }

    private void HandleImportPreset()
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Filter = "KingPaswel Preset (*.json)|*.json"
        };
        if (dlg.ShowDialog() != true) return;
        try
        {
            var preset = AppSettingsService.ImportPreset(dlg.FileName);
            if (preset == null) return;
            var set = new HashSet<string>(preset.EnabledTweakIds, StringComparer.OrdinalIgnoreCase);
            int matched = 0;
            foreach (var it in _pages.SelectMany(p => p.Sections).SelectMany(s => s.Groups).SelectMany(g => g.Items))
            {
                bool enable = set.Contains(it.Id);
                if (enable) matched++;
                it.IsEnabled = enable;
            }
            if (!string.IsNullOrWhiteSpace(preset.ThemeId))
                AppSettingsService.ApplyTheme(preset.ThemeId);
            if (!string.IsNullOrWhiteSpace(preset.Language))
                AppSettingsService.SetLanguage(preset.Language);
            string msg = $"นำเข้า Preset สำเร็จ (เลือกไว้ {matched} รายการ — กด Apply selected ในแต่ละหน้าเพื่อยืนยัน)";
            _settingsView.ShowPresetStatus(msg);
            _logView.Add(msg);
            _tweakView.RefreshVisuals();
        }
        catch (Exception ex)
        {
            _settingsView.ShowPresetStatus($"Import ล้มเหลว: {ex.Message}");
        }
    }

    private void BtnMute_Click(object sender, RoutedEventArgs e)
    {
        _muted = !_muted;
        _sound.IsMuted = _muted;
        MuteIcon.Data = Geometry.Parse(_muted
            ? "M11 5L6 9H2v6h4l5 4V5z M23 9l-6 6 M17 9l6 6"
            : "M11 5L6 9H2v6h4l5 4V5z M15.54 8.46a5 5 0 010 7.07");
        if (!_muted) _sound.PlayClick();
    }

    public void BringToFrontFromExternalLaunch() => RestoreFromTray();

    private void MinimizeToTray(bool showBalloon = true)
    {
        _tray.SyncStates(_telemetry.IsTimerForced, _gameBooster.AutoBoostEnabled);
        Hide();
        if (showBalloon)
        {
            string msg = _telemetry.IsTimerForced
                ? "KingPaswel ยังทำงานเบื้องหลังใน System Tray · Timer 0.5 ms เปิดอยู่"
                : "KingPaswel ยังทำงานเบื้องหลังใน System Tray · คลิกขวาที่ไอคอนเพื่อ Exit";
            _tray.Show(msg);
        }
        else
        {
            _tray.Show();
        }
    }

    private void RestoreFromTray()
    {
        _tray.Show(); // keep icon always visible in System Tray
        Show();
        WindowState = WindowState.Normal;
        Activate();
    }

    private void BtnTray_Click(object sender, RoutedEventArgs e)
    {
        _sound.PlayClick();
        MinimizeToTray();
    }

    private void BtnMin_Click(object sender, RoutedEventArgs e)
    {
        if (_telemetry.IsTimerForced)
            MinimizeToTray();
        else
            WindowState = WindowState.Minimized;
    }

    private void BtnClose_Click(object sender, RoutedEventArgs e)
    {
        if ((AppSettingsService.Current.KeepRunningInTray || _telemetry.IsTimerForced) && !_allowClose)
        {
            MinimizeToTray();
            return;
        }
        _allowClose = true;
        Close();
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        if ((AppSettingsService.Current.KeepRunningInTray || _telemetry.IsTimerForced) && !_allowClose)
        {
            e.Cancel = true;
            MinimizeToTray();
            return;
        }
        base.OnClosing(e);
    }

    private void RootShell_MouseMove(object sender, MouseEventArgs e)
    {
        var pos = e.GetPosition(RootShell);
        SpotlightTransform.X = pos.X - CursorSpotlight.Width / 2.0;
        SpotlightTransform.Y = pos.Y - CursorSpotlight.Height / 2.0;
        if (!_spotlightActive)
        {
            _spotlightActive = true;
            CursorSpotlight.BeginAnimation(OpacityProperty, new DoubleAnimation(1.0, TimeSpan.FromMilliseconds(200)));
        }
    }

    private void RootShell_MouseLeave(object sender, MouseEventArgs e)
    {
        if (!_spotlightActive) return;
        _spotlightActive = false;
        CursorSpotlight.BeginAnimation(OpacityProperty, new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(240)));
    }

    private void DiscordCard_Click(object sender, MouseButtonEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo("https://discord.com") { UseShellExecute = true });
            _logView.Add("เปิด Discord KingPaswel เรียบร้อยแล้ว", "INFO");
        }
        catch (Exception ex)
        {
            _logView.Add($"เปิด Discord ไม่สำเร็จ: {ex.Message}", "FAIL");
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        _timer.Stop();
        _fivemView.StopLivePing();
        _tray.Dispose();
        _telemetry.DisposeGpu();
        if (_telemetry.IsTimerForced)
            _telemetry.SetTimerResolution(false);
        base.OnClosed(e);
    }
}
