using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using KingPaswel.Services;

namespace KingPaswel.Views;

public partial class FiveMManagerView : UserControl
{
    private readonly FiveMManagerService _svc;
    private readonly List<Button> _prioButtons = new();
    private readonly List<(int coreIdx, Button btn)> _coreButtons = new();

    private string _selectedPriority;
    private long _selectedMask;
    private int _lastDetectedCount;

    public event Action<string>? LogMessage;

    public int CoreButtonCount => _coreButtons.Count;
    public int DetectedProcessCount => _lastDetectedCount;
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

        BuildPriorityButtons();
        BuildCoreButtons();
        ApplyLanguage();
        RefreshAll();
    }

    public void ApplyLanguage()
    {
        TxtTitle.Text = AppSettingsService.T("FiveM Affinity & Priority", "FiveM Affinity & Priority");
        TxtAutoLabel.Text = AppSettingsService.T("ตั้งอัตโนมัติ", "Auto-Apply");
        BtnRefresh.Content = AppSettingsService.T("สแกน FiveM", "Scan FiveM");
        TxtPrioHdr.Text = AppSettingsService.T("ลำดับความสำคัญ CPU", "CPU PRIORITY");
        TxtPrioSub.Text = AppSettingsService.T("เลือกลำดับความสำคัญ CPU ให้ FiveM (แนะนำ High)", "Select CPU scheduling priority for FiveM (High recommended)");
        TxtRtWarn.Text = AppSettingsService.T("⚠ RealTime อาจทำให้เมาส์/คีย์บอร์ดกระตุก แนะนำ High แทน", "⚠ RealTime can starve mouse/keyboard input. High is recommended.");
        ChkIncludeSub.Content = AppSettingsService.T("ปรับรวม SubProcess / ChromeBrowser ด้วย", "Also apply to SubProcess / ChromeBrowser");
        TxtAffHdr.Text = AppSettingsService.T("จัดการคอร์ CPU (AFFINITY)", "CPU AFFINITY MANAGER");
        TxtAffSub.Text = AppSettingsService.T($"เลือกคอร์/เธรด CPU ที่ให้ FiveM ทำงาน ({_svc.CoreCount} threads)", $"Choose which CPU cores/threads FiveM may use ({_svc.CoreCount} threads)");
        BtnApplyLive.Content = AppSettingsService.T("ใช้งานกับ FiveM ทันที", "Apply to Running FiveM");
        BtnSaveReg.Content = AppSettingsService.T("บันทึกถาวร (Registry IFEO)", "Save Persistent Priority (IFEO)");
        BtnClearReg.Content = AppSettingsService.T("คืนค่า Priority เริ่มต้น", "Restore Default Priority");
        RefreshPriorityVisuals();
        RefreshCoreVisuals();
        RefreshProcessStatusText(_lastDetectedCount);
    }

    public void RefreshTheme()
    {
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
            ? Visibility.Visible
            : Visibility.Collapsed;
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
            // Keep at least 1 core selected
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
        TxtActionFeedback.Text = msgs.FirstOrDefault() ?? "";
        if (ok > 0)
            TxtActionFeedback.Text = AppSettingsService.T(
                $"ใช้งานสำเร็จ {ok} โปรเซส{(fail > 0 ? $" (ผิดพลาด {fail})" : "")}",
                $"Applied to {ok} process(es){(fail > 0 ? $" ({fail} failed)" : "")}");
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
}
