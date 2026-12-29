using System.Windows;
using System.Windows.Controls;
using KingPaswel.Services;

namespace KingPaswel.Views;

public partial class DiskAnalyzerView : UserControl
{
    private readonly DiskSpaceAnalyzerService _svc = new();
    private CancellationTokenSource? _cts;
    private DiskScanResult? _lastResult;
    private bool _showingFolders = true;

    public event Action<string>? LogMessage;
    public int DriveCount => CmbDrives.Items.Count;

    public DiskAnalyzerView()
    {
        InitializeComponent();
        LoadDrives();
        ApplyLanguage();
    }

    public void ApplyLanguage()
    {
        TxtDiskTitle.Text = AppSettingsService.T("วิเคราะห์พื้นที่ดิสก์", "Disk Space Analyzer");
        BtnScan.Content = AppSettingsService.T("เริ่มสแกนพื้นที่", "Start Scan");
        BtnCancel.Content = AppSettingsService.T("หยุด", "Stop");
        TxtDiskSafety.Text = AppSettingsService.T(
            "ป้องกันการลบโฟลเดอร์ระบบสำคัญอัตโนมัติ · การลบจะย้ายลงถังขยะ (Recycle Bin) กู้คืนได้",
            "System folders are protected · Deleted items go safely to Recycle Bin");
        if (_lastResult == null)
        {
            TxtScanStatus.Text = AppSettingsService.T(
                "เลือกไดรฟ์แล้วกด 'เริ่มสแกนพื้นที่' เพื่อหาโฟลเดอร์และไฟล์ขนาดใหญ่ (ไฟล์ >= 50 MB)",
                "Select a drive and click 'Start Scan' to locate large folders and files (>= 50 MB)");
            TxtEmpty.Text = AppSettingsService.T(
                "ยังไม่มีผลการสแกน — กดปุ่ม 'เริ่มสแกนพื้นที่' ด้านบนเพื่อตรวจสอบพื้นที่ไดรฟ์",
                "No scan results yet — click 'Start Scan' above to inspect drive usage");
            BtnShowFolders.Content = AppSettingsService.T("โฟลเดอร์ขนาดใหญ่ (0)", "Large Folders (0)");
            BtnShowFiles.Content = AppSettingsService.T("ไฟล์ขนาดใหญ่ >= 50 MB (0)", "Large Files >= 50 MB (0)");
        }
        else
        {
            BtnShowFolders.Content = $"{AppSettingsService.T("โฟลเดอร์ขนาดใหญ่", "Large Folders")} ({_lastResult.TopFolders.Count})";
            BtnShowFiles.Content = $"{AppSettingsService.T("ไฟล์ขนาดใหญ่ >= 50 MB", "Large Files >= 50 MB")} ({_lastResult.TopFiles.Count})";
        }
    }

    public void RefreshTheme()
    {
        BtnShowFolders.Style = (Style)FindResource(_showingFolders ? "PrimaryAmberButton" : "DarkGlassButton");
        BtnShowFiles.Style = (Style)FindResource(_showingFolders ? "DarkGlassButton" : "PrimaryAmberButton");
    }

    private void LoadDrives()
    {
        var drives = _svc.GetFixedDrives();
        CmbDrives.ItemsSource = drives;
        if (drives.Count > 0)
        {
            CmbDrives.SelectedIndex = 0;
            BarDriveUsage.Value = drives[0].UsedPercent;
        }
    }

    private void CmbDrives_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (CmbDrives.SelectedItem is DriveSummaryInfo d)
            BarDriveUsage.Value = d.UsedPercent;
    }

    private async void BtnScan_Click(object sender, RoutedEventArgs e)
    {
        if (CmbDrives.SelectedItem is not DriveSummaryInfo drive) return;
        _cts?.Cancel();
        _cts = new CancellationTokenSource();

        BtnScan.IsEnabled = false;
        BtnCancel.Visibility = Visibility.Visible;
        TxtEmpty.Visibility = Visibility.Collapsed;
        var prog = new Progress<string>(msg => TxtScanStatus.Text = msg);

        try
        {
            var res = await _svc.ScanDriveAsync(drive.Root, prog, _cts.Token);
            _lastResult = res;
            TxtScanStatus.Text = $"สแกน {res.DriveRoot} เสร็จใน {res.Elapsed.TotalSeconds:0.0}s · {res.ScannedFiles:N0} ไฟล์ · พื้นที่ว่าง {KingPaswel.Models.CleanupItem.FormatBytes(res.FreeBytes)}";
            LogMessage?.Invoke($"Disk Analyzer: สแกน {res.DriveRoot} พบโฟลเดอร์ใหญ่ {res.TopFolders.Count} และไฟล์ใหญ่ {res.TopFiles.Count} รายการ");
            RefreshList();
        }
        catch (OperationCanceledException)
        {
            TxtScanStatus.Text = "ยกเลิกการสแกนแล้ว";
        }
        finally
        {
            BtnScan.IsEnabled = true;
            BtnCancel.Visibility = Visibility.Collapsed;
        }
    }

    private void BtnCancel_Click(object sender, RoutedEventArgs e) => _cts?.Cancel();

    private void BtnShowFolders_Click(object sender, RoutedEventArgs e)
    {
        _showingFolders = true;
        RefreshTheme();
        RefreshList();
    }

    private void BtnShowFiles_Click(object sender, RoutedEventArgs e)
    {
        _showingFolders = false;
        RefreshTheme();
        RefreshList();
    }

    private void RefreshList()
    {
        if (_lastResult == null)
        {
            EntriesList.ItemsSource = null;
            TxtEmpty.Visibility = Visibility.Visible;
            return;
        }

        BtnShowFolders.Content = $"โฟลเดอร์ขนาดใหญ่ ({_lastResult.TopFolders.Count})";
        BtnShowFiles.Content = $"ไฟล์ขนาดใหญ่ >= 50 MB ({_lastResult.TopFiles.Count})";

        var items = _showingFolders ? _lastResult.TopFolders : _lastResult.TopFiles;
        EntriesList.ItemsSource = items;
        TxtEmpty.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (items.Count == 0)
            TxtEmpty.Text = _showingFolders ? "ไม่พบโฟลเดอร์ขนาดใหญ่" : "ไม่พบไฟล์ขนาด >= 50 MB";
    }

    private void BtnOpen_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button b && b.Tag is DiskEntryItem item)
            DiskSpaceAnalyzerService.OpenInExplorer(item);
    }

    private void BtnDelete_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button b || b.Tag is not DiskEntryItem item) return;
        string kind = item.IsDirectory ? "โฟลเดอร์" : "ไฟล์";
        if (MessageBox.Show($"ต้องการย้าย{kind}\n'{item.FullPath}'\nขนาด {item.SizeText} ลงถังขยะ (Recycle Bin) หรือไม่?",
                "ยืนยันการลบลงถังขยะ", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            return;

        var (ok, msg) = DiskSpaceAnalyzerService.DeleteToRecycleBin(item);
        TxtScanStatus.Text = msg;
        LogMessage?.Invoke(msg);
        if (ok && _lastResult != null)
        {
            if (item.IsDirectory) _lastResult.TopFolders.Remove(item);
            else _lastResult.TopFiles.Remove(item);
            LoadDrives();
            RefreshList();
        }
    }
}
