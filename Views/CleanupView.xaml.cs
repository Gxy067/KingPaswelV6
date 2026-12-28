using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using KingPaswel.Models;
using KingPaswel.Services;

namespace KingPaswel.Views;

public partial class CleanupView : UserControl
{
    private readonly CleanupService _cleanup;
    private readonly ObservableCollection<CleanupItem> _items = new();
    private bool _scannedOnce;

    public event Action<string>? LogMessage;

    public CleanupView(CleanupService cleanup)
    {
        InitializeComponent();
        _cleanup = cleanup;
        foreach (var it in _cleanup.CreateItems()) _items.Add(it);
        CleanupList.ItemsSource = _items;
        UpdateFooter();
    }

    public void UpdateMemory(TelemetrySnapshot s)
    {
        TxtMemSummary.Text = $"ใช้อยู่ {s.RamUsedGb:0.0} / {s.RamTotalGb:0.0} GB ({s.RamPercent}%) · ว่าง {s.RamFreeMb:N0} MB";
        BarMem.Value = s.RamPercent;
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

    public async Task<long> RunScanForTestAsync()
    {
        await _cleanup.ScanAllAsync(_items);
        UpdateFooter();
        return _items.Sum(i => i.SizeBytes);
    }

    public int ItemCount => _items.Count;
    public IReadOnlyList<CleanupItem> Items => _items;

    private void BtnReduceRam_Click(object sender, RoutedEventArgs e)
    {
        var (freedMb, trimmed) = _cleanup.ReduceMemory();
        LogMessage?.Invoke($"คืนแรมสำเร็จ - ปรับ working set {trimmed} โปรเซส (คืนได้ {freedMb} MB)");
    }
}
