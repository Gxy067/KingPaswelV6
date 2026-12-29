using System.Collections.ObjectModel;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using KingPaswel.Models;
using KingPaswel.Services;
using Microsoft.Win32;

namespace KingPaswel.Views;

public partial class LogView : UserControl
{
    private const int MaxEntries = 5000;
    private readonly List<LogEntry> _allEntries = new();
    private string _activeFilter = "ALL";
    private string _searchQuery = "";

    private int _cntOk, _cntAlready, _cntSkip, _cntFail;

    public ObservableCollection<LogEntry> Entries { get; } = new();
    public int TotalCount => _allEntries.Count;
    public int OkCount => _cntOk;
    public int AlreadyCount => _cntAlready;
    public int SkipCount => _cntSkip;
    public int FailCount => _cntFail;

    public LogView()
    {
        InitializeComponent();
        LogList.ItemsSource = Entries;
        ApplyLanguage();
        UpdateFilterVisuals();
    }

    public void ApplyLanguage()
    {
        TxtLogEyebrow.Text = AppSettingsService.T("บันทึกกิจกรรมระบบ", "ACTIVITY STREAM");
        TxtLogTitle.Text = AppSettingsService.T("บันทึกระบบ (Log)", "System Log");
        BtnCopyLog.Content = AppSettingsService.T("คัดลอก", "Copy");
        BtnExportLog.Content = AppSettingsService.T("ส่งออก .txt", "Export .txt");
        BtnClearLog.Content = AppSettingsService.T("ล้างบันทึก", "Clear");
        TxtSearchHint.Text = AppSettingsService.T("ค้นหา Log...", "Search log...");
        UpdateCounts();
        UpdateFilterVisuals();
    }

    public void RefreshTheme() => UpdateFilterVisuals();

    public void SetFilter(string level)
    {
        _activeFilter = string.IsNullOrWhiteSpace(level) ? "ALL" : level.ToUpperInvariant();
        RebuildView();
        UpdateFilterVisuals();
    }

    public void Add(string message, string? explicitLevel = null)
    {
        var entry = CreateEntry(message, explicitLevel);
        if (Dispatcher.CheckAccess())
        {
            AppendEntryOnUi(entry);
            ScrollToBottom();
        }
        else
        {
            Dispatcher.BeginInvoke(() =>
            {
                AppendEntryOnUi(entry);
                ScrollToBottom();
            });
        }
    }

    public void AddBatch(IEnumerable<(string message, string? level)> items)
    {
        var list = items.Select(x => CreateEntry(x.message, x.level)).ToList();
        if (list.Count == 0) return;

        void Apply()
        {
            foreach (var entry in list)
                AppendEntryOnUi(entry);
            ScrollToBottom();
        }

        if (Dispatcher.CheckAccess()) Apply();
        else Dispatcher.BeginInvoke(Apply);
    }

    private static LogEntry CreateEntry(string message, string? explicitLevel)
    {
        string level = !string.IsNullOrWhiteSpace(explicitLevel)
            ? explicitLevel.ToUpperInvariant()
            : ClassifyLevel(message);

        var (tagText, fg, bg, border) = level switch
        {
            "OK"      => ("OK",      "#4ADE80", "#0E2417", "#1F5E39"),
            "ALREADY" => ("ON",      "#7DD3FC", "#0E1D2B", "#1E4B6E"),
            "SKIP"    => ("SKIP",    "#FBBF24", "#261B0A", "#6E4C14"),
            "FAIL"    => ("FAIL",    "#F87171", "#2A1112", "#7A2424"),
            "BOOST"   => ("BOOST",   "#FFC14D", "#281D09", "#875C16"),
            "DNS"     => ("DNS",     "#60A5FA", "#0E1A2E", "#1E3F73"),
            "RAM"     => ("RAM",     "#A78BFA", "#1C1430", "#4A3280"),
            "GAME"    => ("GAME",    "#34D399", "#0D241E", "#1E6652"),
            _         => ("INFO",    "#B2B6C4", "#1A1D28", "#2C3042")
        };

        return new LogEntry
        {
            Timestamp = DateTime.Now.ToString("HH:mm:ss"),
            Message = message,
            Level = level,
            TagText = tagText,
            TagFg = fg,
            TagBg = bg,
            TagBorder = border
        };
    }

    private static string ClassifyLevel(string message)
    {
        string m = message ?? "";
        string up = m.ToUpperInvariant();

        if (up.StartsWith("[FAIL]") || m.StartsWith("ล้มเหลว") || up.Contains("ERROR:") || up.Contains("ไม่สำเร็จ"))
            return "FAIL";
        if (up.StartsWith("[SKIP]") || m.Contains("ข้ามค่าเสี่ยง") || m.Contains("ข้าม:"))
            return "SKIP";
        if (up.StartsWith("[ALREADY]") || m.StartsWith("เปิดอยู่แล้ว"))
            return "ALREADY";
        if (up.StartsWith("[OK]") || m.StartsWith("เปิด ") || m.StartsWith("ปิด ") || up.StartsWith("APPLIED"))
            return "OK";
        if (up.StartsWith("[BOOST]") || m.Contains("QUICK BOOST"))
            return "BOOST";
        if (up.StartsWith("[DNS]") || up.StartsWith("DNS RACE") || up.StartsWith("DNS "))
            return "DNS";
        if (up.StartsWith("[RAM]") || up.StartsWith("RAM TRIM") || up.Contains("STANDBY"))
            return "RAM";
        if (up.StartsWith("[GAME]") || up.StartsWith("GAME BOOSTER"))
            return "GAME";
        return "INFO";
    }

    private void AppendEntryOnUi(LogEntry entry)
    {
        if (_allEntries.Count >= MaxEntries)
        {
            var removed = _allEntries[0];
            _allEntries.RemoveAt(0);
            DecrementCount(removed.Level);
            if (Entries.Count > 0 && ReferenceEquals(Entries[0], removed))
                Entries.RemoveAt(0);
        }

        _allEntries.Add(entry);
        IncrementCount(entry.Level);
        if (MatchesFilter(entry))
            Entries.Add(entry);
        UpdateCounts();
    }

    private void IncrementCount(string level)
    {
        switch (level)
        {
            case "OK": _cntOk++; break;
            case "ALREADY": _cntAlready++; break;
            case "SKIP": _cntSkip++; break;
            case "FAIL": _cntFail++; break;
        }
    }

    private void DecrementCount(string level)
    {
        switch (level)
        {
            case "OK": _cntOk = Math.Max(0, _cntOk - 1); break;
            case "ALREADY": _cntAlready = Math.Max(0, _cntAlready - 1); break;
            case "SKIP": _cntSkip = Math.Max(0, _cntSkip - 1); break;
            case "FAIL": _cntFail = Math.Max(0, _cntFail - 1); break;
        }
    }

    private bool MatchesFilter(LogEntry e)
    {
        if (_activeFilter != "ALL" && e.Level != _activeFilter)
            return false;
        if (!string.IsNullOrEmpty(_searchQuery) &&
            !e.Message.Contains(_searchQuery, StringComparison.OrdinalIgnoreCase) &&
            !e.TagText.Contains(_searchQuery, StringComparison.OrdinalIgnoreCase))
            return false;
        return true;
    }

    private void RebuildView()
    {
        Entries.Clear();
        foreach (var e in _allEntries)
        {
            if (MatchesFilter(e))
                Entries.Add(e);
        }
        UpdateCounts();
    }

    private void UpdateCounts()
    {
        string unit = AppSettingsService.T("รายการ", "EVENTS");
        TxtCount.Text = _activeFilter == "ALL" && string.IsNullOrEmpty(_searchQuery)
            ? $"{_allEntries.Count} {unit}"
            : $"{Entries.Count} / {_allEntries.Count} {unit}";

        BtnFilterAll.Content = $"ALL ({_allEntries.Count})";
        BtnFilterOk.Content = $"OK ({_cntOk})";
        BtnFilterAlready.Content = $"ON ({_cntAlready})";
        BtnFilterSkip.Content = $"SKIP ({_cntSkip})";
        BtnFilterFail.Content = $"FAIL ({_cntFail})";
    }

    private void UpdateFilterVisuals()
    {
        var accentBorder = TryFindResource("AmberBrush") as Brush ?? Brushes.Orange;
        var accentBg = TryFindResource("AmberTintBgBrush") as Brush ?? Brushes.Transparent;
        var defaultBorder = new SolidColorBrush(Color.FromRgb(0x2A, 0x2D, 0x3B));
        var defaultBg = new SolidColorBrush(Color.FromRgb(0x14, 0x15, 0x1C));

        foreach (var btn in new[] { BtnFilterAll, BtnFilterOk, BtnFilterAlready, BtnFilterSkip, BtnFilterFail })
        {
            bool active = string.Equals(btn.Tag as string, _activeFilter, StringComparison.OrdinalIgnoreCase);
            btn.BorderBrush = active ? accentBorder : defaultBorder;
            btn.Background = active ? accentBg : defaultBg;
        }
    }

    private void ScrollToBottom()
    {
        if (Entries.Count > 0)
            LogList.ScrollIntoView(Entries[^1]);
    }

    private string BuildPlainText()
    {
        var sb = new StringBuilder();
        foreach (var e in Entries)
            sb.AppendLine($"[{e.Timestamp}] [{e.TagText}] {e.Message}");
        return sb.ToString();
    }

    private void FilterBtn_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string level)
            SetFilter(level);
    }

    private void TxtSearch_TextChanged(object sender, TextChangedEventArgs e)
    {
        _searchQuery = TxtSearch.Text?.Trim() ?? "";
        TxtSearchHint.Visibility = string.IsNullOrEmpty(TxtSearch.Text) ? Visibility.Visible : Visibility.Collapsed;
        RebuildView();
    }

    private void BtnCopyLog_Click(object sender, RoutedEventArgs e)
    {
        if (Entries.Count == 0) return;
        try
        {
            Clipboard.SetText(BuildPlainText());
            BtnCopyLog.Content = AppSettingsService.T("คัดลอกแล้ว ✓", "Copied ✓");
            var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1.4) };
            t.Tick += (_, _) =>
            {
                t.Stop();
                BtnCopyLog.Content = AppSettingsService.T("คัดลอก", "Copy");
            };
            t.Start();
        }
        catch { }
    }

    private void BtnExportLog_Click(object sender, RoutedEventArgs e)
    {
        if (_allEntries.Count == 0) return;
        var dlg = new SaveFileDialog
        {
            Filter = "Text Log (*.txt)|*.txt",
            FileName = $"KingPaswel_Log_{DateTime.Now:yyyyMMdd_HHmmss}.txt"
        };
        if (dlg.ShowDialog() != true) return;
        var sb = new StringBuilder();
        foreach (var item in _allEntries)
            sb.AppendLine($"[{item.Timestamp}] [{item.TagText}] {item.Message}");
        File.WriteAllText(dlg.FileName, sb.ToString(), Encoding.UTF8);
    }

    private void BtnClearLog_Click(object sender, RoutedEventArgs e)
    {
        _allEntries.Clear();
        Entries.Clear();
        _cntOk = _cntAlready = _cntSkip = _cntFail = 0;
        UpdateCounts();
    }
}
