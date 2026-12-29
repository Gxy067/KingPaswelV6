using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using KingPaswel.Services;

namespace KingPaswel.Views;

public partial class DiagnoseView : UserControl
{
    private readonly SmartDiagnoseService _service;
    private readonly ObservableCollection<DiagnoseFinding> _findings = new();
    private bool _scanning;
    private bool _hasScanned;

    public event Action? BackRequested;
    public event Action? ExportReportRequested;
    public event Action<string>? NavigateRequested;
    public event Action<string>? LogMessage;
    public event Action? StateChanged;

    public DiagnoseReport? LastReport { get; private set; }
    public int LastScore { get; private set; }
    public int FindingCount => _findings.Count;

    public DiagnoseView(SmartDiagnoseService service)
    {
        InitializeComponent();
        _service = service;
        FindingsList.ItemsSource = _findings;
        ApplyLanguage();
    }

    public void ApplyLanguage()
    {
        TxtDiagEyebrow.Text = AppSettingsService.T("วิเคราะห์สุขภาพระบบ // HEALTH ANALYZER", "SMART DIAGNOSE // HEALTH ANALYZER");
        TxtDiagTitle.Text = AppSettingsService.T("คะแนนสุขภาพเครื่อง", "System Health Score");
        BtnBack.Content = AppSettingsService.T("← หน้าหลัก", "← Dashboard");
        BtnExportRep.Content = AppSettingsService.T("ส่งออกรายงาน", "Export Report");
        BtnScan.Content = AppSettingsService.T("สแกนใหม่", "Rescan");
        TxtFindingsHdr.Text = AppSettingsService.T("ผลการวิเคราะห์ (เรียงจากตัวการที่กระทบมากที่สุด)", "Findings (Sorted by Impact)");
        if (!_hasScanned)
        {
            TxtHeadline.Text = AppSettingsService.T("กด 'สแกนใหม่' เพื่อวิเคราะห์ทั้ง 9 มิติของเครื่องของคุณ", "Click 'Rescan' to analyze all 9 performance checks");
            BtnFixAll.Content = AppSettingsService.T("แก้ไขอัตโนมัติทั้งหมด", "Fix All Recommended");
        }
    }

    public void EnsureScanned()
    {
        if (_hasScanned || _scanning) return;
        _ = RunScanAsync();
    }

    public void RefreshTheme()
    {
        if (_hasScanned) UpdateScoreVisual(LastScore);
    }

    public async Task<DiagnoseReport> RunScanAsync()
    {
        if (_scanning)
            return new DiagnoseReport { Score = LastScore, Findings = _findings.ToList() };

        _scanning = true;
        BtnScan.IsEnabled = false;
        BtnFixAll.IsEnabled = false;
        var prog = new Progress<string>(msg => TxtProgress.Text = msg);

        try
        {
            var report = await _service.RunFullDiagnoseAsync(prog);
            LastReport = report;
            _hasScanned = true;
            LastScore = report.Score;

            TxtScore.Text = report.Score.ToString();
            TxtGrade.Text = $"GRADE {report.Grade}";
            TxtHeadline.Text = report.Headline;
            TxtProgress.Text = $"สแกนครบ 9 มิติ · DNS เร็วสุด: {report.BestDnsLabel} ({report.BestDnsMs:0.0} ms)";
            TxtScanTime.Text = $"@ {report.ScannedAt:HH:mm:ss}";

            TxtCritCount.Text = report.CriticalCount.ToString();
            TxtWarnCount.Text = report.WarningCount.ToString();
            TxtGoodCount.Text = report.GoodCount.ToString();
            TxtFixCount.Text = report.AutoFixableCount.ToString();

            UpdateScoreVisual(report.Score);

            _findings.Clear();
            foreach (var f in report.Findings) _findings.Add(f);

            BtnFixAll.Content = report.AutoFixableCount > 0
                ? $"Fix All Recommended ({report.AutoFixableCount})"
                : "ไม่มีรายการที่ต้องแก้";
            BtnFixAll.IsEnabled = report.AutoFixableCount > 0;

            LogMessage?.Invoke($"Smart Diagnose: คะแนนสุขภาพ {report.Score}/100 (Grade {report.Grade}) · Auto-fixable {report.AutoFixableCount} รายการ");
            return report;
        }
        finally
        {
            _scanning = false;
            BtnScan.IsEnabled = true;
        }
    }

    private void UpdateScoreVisual(int score)
    {
        Color c = score >= 85
            ? Color.FromRgb(0x4A, 0xDE, 0x80)
            : score >= 65
                ? AppSettingsService.CurrentTheme.Main
                : score >= 50
                    ? Color.FromRgb(0xFB, 0x92, 0x3C)
                    : Color.FromRgb(0xF8, 0x71, 0x71);
        ScoreRingBorder.Stroke = new SolidColorBrush(c);
        TxtScore.Foreground = new SolidColorBrush(c);
    }

    private void BtnBack_Click(object sender, RoutedEventArgs e) => BackRequested?.Invoke();
    private void BtnExportRep_Click(object sender, RoutedEventArgs e) => ExportReportRequested?.Invoke();

    private async void BtnScan_Click(object sender, RoutedEventArgs e) => await RunScanAsync();

    private async void BtnAction_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button b || b.Tag is not DiagnoseFinding f) return;
        if (!f.CanAutoFix)
        {
            if (f.ActionTarget != "none")
                NavigateRequested?.Invoke(f.ActionTarget);
            return;
        }

        b.IsEnabled = false;
        var (ok, msg) = await _service.ApplySingleFixAsync(f);
        f.StatusNote = msg;
        if (ok) f.IsFixed = true;
        LogMessage?.Invoke($"Diagnose Fix [{f.Category}]: {msg}");
        StateChanged?.Invoke();
        b.IsEnabled = true;
        if (ok) await RunScanAsync();
    }

    private async void BtnFixAll_Click(object sender, RoutedEventArgs e)
    {
        var fixList = _findings.Where(f => f.CanAutoFix && !f.IsFixed).ToList();
        if (fixList.Count == 0) return;

        BtnFixAll.IsEnabled = false;
        BtnScan.IsEnabled = false;
        int okCnt = 0, failCnt = 0;

        foreach (var f in fixList)
        {
            TxtProgress.Text = $"กำลังแก้ไข {f.Category}: {f.Title}...";
            var (ok, msg) = await _service.ApplySingleFixAsync(f);
            f.StatusNote = msg;
            if (ok) { f.IsFixed = true; okCnt++; } else failCnt++;
            LogMessage?.Invoke($"Fix All [{f.Category}]: {msg}");
        }

        StateChanged?.Invoke();
        await RunScanAsync();
        TxtProgress.Text = $"Fix All เสร็จสิ้น: สำเร็จ {okCnt} รายการ{(failCnt > 0 ? $" · ข้าม/ต้องสิทธิ์ Admin {failCnt} รายการ" : "")} — คะแนนอัปเดตแล้ว!";
    }
}
