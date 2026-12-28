using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using KingPaswel.Services;

namespace KingPaswel.Views;

public partial class StartupServicesView : UserControl
{
    private readonly StartupAndServicesManager _mgr = new();
    private List<StartupAppItem> _allApps = new();
    private List<WindowsServiceItem> _allServices = new();
    private bool _showingApps = true;
    private bool _loadedOnce;

    public event Action<string>? LogMessage;

    public int StartupAppCount => _allApps.Count;
    public int ServiceCount => _allServices.Count;

    public StartupServicesView()
    {
        InitializeComponent();
        ApplyLanguage();
    }

    public void ApplyLanguage()
    {
        TxtTitle.Text = AppSettingsService.T("Startup Apps & Services", "Startup Apps & Services");
        TxtHint.Text = AppSettingsService.T(
            "ปิดโปรแกรม/เซอร์วิสที่ไม่จำเป็นเพื่อเปิดเครื่องไวและลด RAM เบื้องหลัง",
            "Disable unused startup apps and background services to reduce RAM & boot time");
        BtnRefresh.Content = AppSettingsService.T("รีเฟรช", "Refresh");
        TabApps.Content = $"{AppSettingsService.T("โปรแกรมเปิดพร้อมเครื่อง", "Startup Apps")} ({_allApps.Count})";
        TabServices.Content = $"{AppSettingsService.T("เซอร์วิสเบื้องหลัง", "Background Services")} ({_allServices.Count})";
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
        ApplyLanguage();
        ApplyFilter();
    }

    private void ApplyFilter()
    {
        string q = TxtSearch.Text.Trim();
        if (_showingApps)
        {
            AppsList.ItemsSource = string.IsNullOrEmpty(q)
                ? _allApps
                : _allApps.Where(a => a.Name.Contains(q, StringComparison.OrdinalIgnoreCase) || a.Command.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();
        }
        else
        {
            ServicesList.ItemsSource = string.IsNullOrEmpty(q)
                ? _allServices
                : _allServices.Where(s => s.DisplayName.Contains(q, StringComparison.OrdinalIgnoreCase) || s.ServiceName.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();
        }
    }

    private void TabApps_Click(object sender, RoutedEventArgs e)
    {
        _showingApps = true;
        TabApps.Style = (Style)FindResource("PrimaryAmberButton");
        TabServices.Style = (Style)FindResource("DarkGlassButton");
        AppsList.Visibility = Visibility.Visible;
        ServicesList.Visibility = Visibility.Collapsed;
        ApplyFilter();
    }

    private void TabServices_Click(object sender, RoutedEventArgs e)
    {
        _showingApps = false;
        TabApps.Style = (Style)FindResource("DarkGlassButton");
        TabServices.Style = (Style)FindResource("PrimaryAmberButton");
        AppsList.Visibility = Visibility.Collapsed;
        ServicesList.Visibility = Visibility.Visible;
        ApplyFilter();
    }

    private void TxtSearch_TextChanged(object sender, TextChangedEventArgs e) => ApplyFilter();

    private void BtnRefresh_Click(object sender, RoutedEventArgs e)
    {
        ReloadAll();
        LogMessage?.Invoke($"รีเฟรชรายการ Startup ({_allApps.Count}) และ Services ({_allServices.Count}) แล้ว");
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
}
