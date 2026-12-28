using System.Collections.ObjectModel;
using System.Windows.Controls;
using KingPaswel.Models;

namespace KingPaswel.Views;

public partial class LogView : UserControl
{
    public ObservableCollection<LogEntry> Entries { get; } = new();

    public LogView()
    {
        InitializeComponent();
        LogList.ItemsSource = Entries;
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
            TxtCount.Text = $"{Entries.Count} EVENTS";
            LogScroll.ScrollToEnd();
        });
    }
}
