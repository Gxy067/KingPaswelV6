using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using KingPaswel.Services;

namespace KingPaswel.Views;

public partial class DebloaterView : UserControl
{
    private readonly DebloaterService _svc = new();
    private readonly ObservableCollection<BloatwareAppItem> _apps = new();
    private bool _loadedOnce;

    public event Action<string>? LogMessage;
    public int AppCount => _apps.Count;
    public int InstalledCount => _apps.Count(a => a.IsInstalled);

    public DebloaterView()
    {
        InitializeComponent();
        AppsList.ItemsSource = _apps;
        ApplyLanguage();
    }

    public void ApplyLanguage()
    {
        TxtDebloatTitle.Text = AppSettingsService.T("ถอนแอพแถม Windows (UWP Debloater)", "Windows Bloatware (UWP) Debloater");
        BtnRescan.Content = AppSettingsService.T("สแกนแอพ", "Scan Apps");
        TxtStatus.Text = AppSettingsService.T(
            "ปิดสวิตช์เพื่อถอนแอพติดเครื่องที่ไม่จำเป็น · เปิดกลับเพื่อติดตั้งคืน (หรือเปิด Microsoft Store)",
            "Toggle OFF to uninstall bloatware · Toggle ON to restore (or open Microsoft Store)");
        if (_apps.Count > 0) UpdateSummary();
        else
        {
            TxtSummary.Text = AppSettingsService.T("ยังไม่ได้สแกนแอพ UWP บนเครื่อง", "Click 'Scan Apps' to inspect installed UWP apps");
            BtnSafeBatch.Content = AppSettingsService.T("ถอนตัวแนะนำ (Safe)", "Remove Safe Batch");
        }
    }

    public void EnsureLoaded()
    {
        if (_loadedOnce) return;
        _loadedOnce = true;
        _ = ScanAsync();
    }

    public async Task ScanAsync()
    {
        BtnRescan.IsEnabled = false;
        BtnSafeBatch.IsEnabled = false;
        TxtSummary.Text = "กำลังสแกนแพ็กเกจ UWP ในเครื่อง...";
        try
        {
            var list = await _svc.ScanInstalledAsync();
            _apps.Clear();
            foreach (var it in list) _apps.Add(it);
            UpdateSummary();
        }
        finally
        {
            BtnRescan.IsEnabled = true;
            BtnSafeBatch.IsEnabled = true;
        }
    }

    private void UpdateSummary()
    {
        int inst = _apps.Count(a => a.IsInstalled);
        int rem = _apps.Count - inst;
        int safeCnt = _apps.Count(a => a.IsInstalled && a.SafeBatchRecommended);
        TxtSummary.Text = $"ติดตั้งอยู่ {inst} แอพ · ถอนออก/ไม่พบ {rem} แอพ · ตัวแนะนำถอนปลอดภัย: {safeCnt} แอพ";
        BtnSafeBatch.Content = safeCnt > 0 ? $"ถอนตัวแนะนำ ({safeCnt})" : "สะอาดเรียบร้อยแล้ว";
        BtnSafeBatch.IsEnabled = safeCnt > 0;
    }

    private async void BtnRescan_Click(object sender, RoutedEventArgs e)
    {
        await ScanAsync();
        LogMessage?.Invoke($"Debloater: สแกนพบแอพติดเครื่องที่ติดตั้งอยู่ {InstalledCount}/{AppCount} รายการ");
    }

    private async void AppToggle_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not ToggleButton tb || tb.Tag is not BloatwareAppItem item) return;
        bool wantInstall = tb.IsChecked == true;
        tb.IsEnabled = false;

        if (!wantInstall)
        {
            if (MessageBox.Show($"ต้องการถอนแอพ '{item.DisplayName}' ออกจากเครื่องหรือไม่?\n(สามารถติดตั้งกลับได้ภายหลัง)",
                    "ยืนยันการถอนแอพ UWP", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            {
                tb.IsChecked = item.IsInstalled;
                tb.IsEnabled = true;
                return;
            }
            TxtStatus.Text = $"กำลังถอน {item.DisplayName}...";
            var (_, msg) = await _svc.RemoveAppAsync(item);
            TxtStatus.Text = msg;
            LogMessage?.Invoke(msg);
        }
        else
        {
            TxtStatus.Text = $"กำลังติดตั้ง {item.DisplayName} กลับ...";
            var (_, msg) = await _svc.ReinstallAppAsync(item);
            TxtStatus.Text = msg;
            LogMessage?.Invoke(msg);
        }

        tb.IsChecked = item.IsInstalled;
        tb.IsEnabled = true;
        UpdateSummary();
    }

    private async void BtnSafeBatch_Click(object sender, RoutedEventArgs e)
    {
        var targets = _apps.Where(a => a.IsInstalled && a.SafeBatchRecommended).ToList();
        if (targets.Count == 0) return;

        string names = string.Join(", ", targets.Select(t => t.DisplayName).Take(8)) + (targets.Count > 8 ? $" และอีก {targets.Count - 8} แอพ" : "");
        if (MessageBox.Show($"ต้องการถอนแอพแถมที่แนะนำ (ปลอดภัย) จำนวน {targets.Count} แอพหรือไม่?\n{names}",
                "ยืนยัน Safe Debloat", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            return;

        BtnSafeBatch.IsEnabled = false;
        BtnRescan.IsEnabled = false;
        int okCnt = 0;
        foreach (var app in targets)
        {
            TxtStatus.Text = $"กำลังถอน {app.DisplayName}...";
            var (ok, msg) = await _svc.RemoveAppAsync(app);
            if (ok) okCnt++;
            LogMessage?.Invoke(msg);
        }
        TxtStatus.Text = $"Safe Debloat เสร็จสิ้น: ถอนสำเร็จ {okCnt}/{targets.Count} แอพ";
        UpdateSummary();
        BtnRescan.IsEnabled = true;
    }
}
