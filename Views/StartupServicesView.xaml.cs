using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using KingPaswel.Services;

namespace KingPaswel.Views;

public partial class StartupServicesView : UserControl
{
    private readonly StartupAndServicesManager _mgr = new();
    private readonly InterruptAffinityService _irq = new();
    private List<StartupAppItem> _allApps = new();
    private List<WindowsServiceItem> _allServices = new();
    private List<IrqDeviceInfo> _allIrq = new();
    private string _activeTab = "apps"; // apps | services | irq
    private bool _loadedOnce;

    public event Action<string>? LogMessage;

    public int StartupAppCount => _allApps.Count;
    public int ServiceCount => _allServices.Count;
    public int IrqDeviceCount => _allIrq.Count;

    public StartupServicesView()
    {
        InitializeComponent();
        ApplyLanguage();
    }

    public void ApplyLanguage()
    {
        TxtTitle.Text = AppSettingsService.T("Startup, Services & IRQ", "Startup, Services & IRQ");
        TxtHint.Text = _activeTab == "irq"
            ? AppSettingsService.T("แยก IRQ ออกจาก Core 0 และเปิด MSI Mode เพื่อลดอาการกระตุก", "Move GPU/NIC IRQs off Core 0 & enable MSI Mode")
            : AppSettingsService.T("ปิดโปรแกรม/เซอร์วิสที่ไม่จำเป็นเพื่อเปิดเครื่องไวและลด RAM", "Disable unused startup apps and background services");
        BtnRefresh.Content = AppSettingsService.T("รีเฟรช", "Refresh");
        TabApps.Content = $"{AppSettingsService.T("โปรแกรมเปิดพร้อมเครื่อง", "Startup Apps")} ({_allApps.Count})";
        TabServices.Content = $"{AppSettingsService.T("เซอร์วิสเบื้องหลัง", "Services")} ({_allServices.Count})";
        TabIrq.Content = $"IRQ Affinity ({_allIrq.Count})";
    }

    public void EnsureLoaded()
    {
        if (_loadedOnce) return;
        _loadedOnce = true;
        ReloadAll();
    }

    public void ReloadAll()
    {
        _allApps = _mgr.LoadStartupApps();
        _allServices = _mgr.LoadServices();
        _allIrq = _irq.ScanDevices();
        ApplyLanguage();
        ApplyFilter();
    }

    public string ActiveTab => _activeTab;

    public void RefreshTheme() => SwitchTab(_activeTab);

    public void SwitchTab(string tab)
    {
        _activeTab = tab;
        TabApps.Style = (Style)FindResource(tab == "apps" ? "PrimaryAmberButton" : "DarkGlassButton");
        TabServices.Style = (Style)FindResource(tab == "services" ? "PrimaryAmberButton" : "DarkGlassButton");
        TabIrq.Style = (Style)FindResource(tab == "irq" ? "PrimaryAmberButton" : "DarkGlassButton");
        AppsList.Visibility = tab == "apps" ? Visibility.Visible : Visibility.Collapsed;
        ServicesList.Visibility = tab == "services" ? Visibility.Visible : Visibility.Collapsed;
        IrqPanel.Visibility = tab == "irq" ? Visibility.Visible : Visibility.Collapsed;
        ApplyLanguage();
        ApplyFilter();
    }

    private void ApplyFilter()
    {
        string q = TxtSearch.Text.Trim();
        if (_activeTab == "apps")
        {
            AppsList.ItemsSource = string.IsNullOrEmpty(q)
                ? _allApps
                : _allApps.Where(a => a.Name.Contains(q, StringComparison.OrdinalIgnoreCase) || a.Command.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();
        }
        else if (_activeTab == "services")
        {
            ServicesList.ItemsSource = string.IsNullOrEmpty(q)
                ? _allServices
                : _allServices.Where(s => s.DisplayName.Contains(q, StringComparison.OrdinalIgnoreCase) || s.ServiceName.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();
        }
        else
        {
            IrqList.ItemsSource = string.IsNullOrEmpty(q)
                ? _allIrq
                : _allIrq.Where(d => d.Name.Contains(q, StringComparison.OrdinalIgnoreCase) || d.DeviceType.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();
        }
    }

    private void TabApps_Click(object sender, RoutedEventArgs e) => SwitchTab("apps");
    private void TabServices_Click(object sender, RoutedEventArgs e) => SwitchTab("services");
    private void TabIrq_Click(object sender, RoutedEventArgs e) => SwitchTab("irq");

    private void TxtSearch_TextChanged(object sender, TextChangedEventArgs e) => ApplyFilter();

    private void BtnRefresh_Click(object sender, RoutedEventArgs e)
    {
        ReloadAll();
        LogMessage?.Invoke($"รีเฟรช Startup ({_allApps.Count}), Services ({_allServices.Count}) และ IRQ Devices ({_allIrq.Count}) แล้ว");
    }

    private void AppToggle_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not ToggleButton tb || tb.Tag is not StartupAppItem item) return;
        bool wantOn = tb.IsChecked == true;
        var (ok, msg) = _mgr.SetStartupAppEnabled(item, wantOn);
        tb.IsChecked = item.IsEnabled;
        LogMessage?.Invoke(ok ? msg : $"ล้มเหลว: {msg}");
    }

    private void ServiceToggle_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not ToggleButton tb || tb.Tag is not WindowsServiceItem svc) return;
        bool wantOn = tb.IsChecked == true;
        var (ok, msg) = _mgr.SetServiceEnabled(svc, wantOn);
        tb.IsChecked = svc.IsEnabled;
        LogMessage?.Invoke(ok ? msg : $"ล้มเหลว: {msg}");
    }

    private void IrqMsiToggle_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not ToggleButton tb || tb.Tag is not IrqDeviceInfo dev) return;
        bool wantOn = tb.IsChecked == true;
        var (ok, msg) = _irq.SetMsiMode(dev, wantOn);
        TxtIrqStatus.Text = msg;
        LogMessage?.Invoke(msg);
        if (!ok) tb.IsChecked = dev.MsiSupported;
        else RefreshIrqListOnly();
    }

    private void BtnIrqOffCore0_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button b || b.Tag is not IrqDeviceInfo dev) return;
        ulong mask = _irq.GetRecommendedMask(dev.DeviceType);
        var (_, msg) = _irq.SetAffinityMask(dev, mask);
        TxtIrqStatus.Text = msg;
        LogMessage?.Invoke(msg);
        RefreshIrqListOnly();
    }

    private void BtnIrqReset_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button b || b.Tag is not IrqDeviceInfo dev) return;
        var (_, msg) = _irq.SetAffinityMask(dev, null);
        TxtIrqStatus.Text = msg;
        LogMessage?.Invoke(msg);
        RefreshIrqListOnly();
    }

    private void BtnOptimizeAllIrq_Click(object sender, RoutedEventArgs e)
    {
        int okCnt = 0, failCnt = 0;
        string lastMsg = "";
        foreach (var dev in _allIrq)
        {
            ulong mask = _irq.GetRecommendedMask(dev.DeviceType);
            var (ok, msg) = _irq.SetAffinityMask(dev, mask);
            lastMsg = msg;
            if (ok) okCnt++; else failCnt++;
        }
        TxtIrqStatus.Text = failCnt > 0 && okCnt == 0
            ? lastMsg
            : $"ย้าย IRQ ออกจาก Core 0 สำเร็จ {okCnt} อุปกรณ์{(failCnt > 0 ? $" · ล้มเหลว {failCnt}" : "")} (รีสตาร์ตเครื่องเพื่อให้มีผล)";
        LogMessage?.Invoke(TxtIrqStatus.Text);
        RefreshIrqListOnly();
    }

    private void RefreshIrqListOnly()
    {
        _allIrq = _irq.ScanDevices();
        IrqList.ItemsSource = null;
        ApplyFilter();
        ApplyLanguage();
    }
}
