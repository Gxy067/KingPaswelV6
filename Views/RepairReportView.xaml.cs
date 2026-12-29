using System.IO;
using System.Windows;
using System.Windows.Controls;
using KingPaswel.Services;

namespace KingPaswel.Views;

public class RepairRowVm
{
    public string Id { get; set; } = "";
    public string Badge { get; set; } = "";
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public string RunLabel { get; set; } = "Run";
}

public partial class RepairReportView : UserControl
{
    private readonly SystemRepairService _repair = new();
    private CancellationTokenSource? _cts;
    private bool _running;

    public event Action<string>? ExportRequested; // "txt" | "html" | "copy"
    public event Action<string>? LogMessage;
    public int RepairCount => SystemRepairService.Actions.Count;

    public RepairReportView()
    {
        InitializeComponent();
        ApplyLanguage();
    }

    public void ApplyLanguage()
    {
        TxtReportHdr.Text = AppSettingsService.T("ส่งออกรายงานสเปก & ซัพพอร์ต", "Spec & Support Report Exporter");
        TxtReportSub.Text = AppSettingsService.T(
            "ส่งออกสเปกเครื่อง, เวอร์ชัน BIOS/ไดรเวอร์ GPU/LAN, คะแนน Smart Diagnose และทวีคที่เปิดอยู่เป็น .txt หรือ .html",
            "Export hardware specs, BIOS/GPU/LAN driver versions, Smart Diagnose score, and active tweaks as .txt or .html");
        BtnCopyDiscord.Content = AppSettingsService.T("คัดลอกส่ง Discord", "Copy Discord");
        BtnExportTxt.Content = AppSettingsService.T("ส่งออก .txt", "Export .txt");
        BtnExportHtml.Content = AppSettingsService.T("ส่งออก .html", "Export .html");

        TxtRepairHdr.Text = AppSettingsService.T("ซ่อมสุขภาพระบบด่วน (Quick Repair)", "System Health Quick Repair");
        TxtRepairSub.Text = AppSettingsService.T(
            "ซ่อมไฟล์ระบบที่เสียหาย / รีเซ็ตเน็ต / รีสตาร์ต Explorer ในคลิกเดียว",
            "Repair system files, reset network stack, or restart Explorer in one click");
        TxtConsoleHdr.Text = AppSettingsService.T("ผลการทำงาน (REPAIR CONSOLE)", "REPAIR CONSOLE OUTPUT");
        BtnStopRepair.Content = AppSettingsService.T("หยุด", "Stop");
        BtnClearConsole.Content = AppSettingsService.T("ล้างข้อความ", "Clear");

        bool en = AppSettingsService.IsEnglish;
        RepairList.ItemsSource = SystemRepairService.Actions.Select(a => new RepairRowVm
        {
            Id = a.Id,
            Badge = a.Badge,
            Title = en ? a.TitleEn : a.TitleTh,
            Description = en ? a.DescEn : a.DescTh,
            RunLabel = en ? "Run Repair" : "รันซ่อม"
        }).ToList();
    }

    public void AppendLine(string line)
    {
        Dispatcher.Invoke(() =>
        {
            if (TxtConsole.Text.Length > 24000)
                TxtConsole.Text = TxtConsole.Text[^14000..];
            TxtConsole.AppendText(Environment.NewLine + line);
            TxtConsole.ScrollToEnd();
        });
    }

    private void BtnCopyDiscord_Click(object sender, RoutedEventArgs e) => ExportRequested?.Invoke("copy");
    private void BtnExportTxt_Click(object sender, RoutedEventArgs e) => ExportRequested?.Invoke("txt");
    private void BtnExportHtml_Click(object sender, RoutedEventArgs e) => ExportRequested?.Invoke("html");

    private async void BtnRunRepair_Click(object sender, RoutedEventArgs e)
    {
        if (_running || sender is not Button b || b.Tag is not string id) return;
        var spec = SystemRepairService.Actions.FirstOrDefault(a => a.Id == id);
        if (spec == null) return;

        string title = AppSettingsService.IsEnglish ? spec.TitleEn : spec.TitleTh;
        if (id != "explorer")
        {
            string q = AppSettingsService.T(
                $"ต้องการรัน '{title}' ตอนนี้หรือไม่?",
                $"Run '{title}' now?");
            if (MessageBox.Show(q, AppSettingsService.T("ยืนยันการซ่อมระบบ", "Confirm System Repair"),
                    MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                return;
        }

        _running = true;
        _cts = new CancellationTokenSource();
        BtnStopRepair.Visibility = Visibility.Visible;
        AppendLine($"--- [{DateTime.Now:HH:mm:ss}] {title} ---");

        try
        {
            var (_, summary) = await _repair.RunActionAsync(id, AppendLine, _cts.Token);
            LogMessage?.Invoke($"Quick Repair [{id}]: {summary}");
        }
        finally
        {
            _running = false;
            BtnStopRepair.Visibility = Visibility.Collapsed;
        }
    }

    private void BtnStopRepair_Click(object sender, RoutedEventArgs e) => _cts?.Cancel();

    private void BtnClearConsole_Click(object sender, RoutedEventArgs e) =>
        TxtConsole.Text = AppSettingsService.T("> พร้อมใช้งาน", "> Ready.");
}
