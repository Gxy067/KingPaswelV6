using System.Collections.ObjectModel;
using System.Windows.Controls;
using KingPaswel.Models;
using KingPaswel.Services;

namespace KingPaswel.Views;

public partial class LogView : UserControl
{
    public ObservableCollection<LogEntry> Entries { get; } = new();

    public LogView()
    {
        InitializeComponent();
        LogList.ItemsSource = Entries;
        ApplyLanguage();
    }

    public void ApplyLanguage()
    {
        TxtLogEyebrow.Text = AppSettingsService.T("บันทึกกิจกรรมระบบ", "ACTIVITY STREAM");
        TxtLogTitle.Text = AppSettingsService.T("บันทึกระบบ (Log)", "System Log");
        BtnClearLog.Content = AppSettingsService.T("ล้างบันทึก", "Clear");
        TxtCount.Text = $"{Entries.Count} {AppSettingsService.T("รายการ", "EVENTS")}";
    }

    public void Add(string message)
    {
        Dispatcher.Invoke(() =>
        {
            Entries.Add(new LogEntry
            {
                Timestamp = DateTime.Now.ToString("HH:mm:ss"),
                Message = message
            });
            TxtCount.Text = $"{Entries.Count} {AppSettingsService.T("รายการ", "EVENTS")}";
            LogScroll.ScrollToEnd();
        });
    }

    private void BtnClearLog_Click(object sender, System.Windows.RoutedEventArgs e)
    {
        Entries.Clear();
        TxtCount.Text = $"0 {AppSettingsService.T("รายการ", "EVENTS")}";
    }
}
