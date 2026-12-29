using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using Microsoft.Win32;

namespace KingPaswel.Models;

public class ObservableObject : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    protected bool SetProperty<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (Equals(field, value)) return false;
        field = value;
        OnPropertyChanged(name);
        return true;
    }
}

public enum TweakActionKind
{
    Registry,
    PowerCfg,
    Netsh,
    BcdEdit,
    TimerService,
    PowerPlan,
    NvidiaProfile,
    QoS,
    InfoOnly
}

public class RegistryOp
{
    public RegistryHive Hive { get; set; } = RegistryHive.LocalMachine;
    public string SubKey { get; set; } = "";
    public string ValueName { get; set; } = "";
    public RegistryValueKind Kind { get; set; } = RegistryValueKind.DWord;
    public object? EnabledValue { get; set; }
    public object? DisabledValue { get; set; } // null means delete value
    public bool DeleteOnDisable { get; set; }
}

public class TweakItem : ObservableObject
{
    private bool _isEnabled;
    private bool _isAppliedOnMachine;
    private bool _isVisible = true;
    private string _detailValue = "";

    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public string? DetailLabel { get; set; }
    public string DetailValue
    {
        get => _detailValue;
        set => SetProperty(ref _detailValue, value);
    }

    public bool IsEnabled
    {
        get => _isEnabled;
        set
        {
            if (SetProperty(ref _isEnabled, value))
            {
                OnPropertyChanged(nameof(HasPendingChange));
            }
        }
    }

    public bool IsAppliedOnMachine
    {
        get => _isAppliedOnMachine;
        set
        {
            if (SetProperty(ref _isAppliedOnMachine, value))
            {
                OnPropertyChanged(nameof(HasPendingChange));
            }
        }
    }

    public bool HasPendingChange => _isEnabled != _isAppliedOnMachine;

    public bool IsVisible
    {
        get => _isVisible;
        set => SetProperty(ref _isVisible, value);
    }

    public bool IsMutuallyExclusive { get; set; }
    public string? SubtitleMeta { get; set; } // e.g., "105 settings" for NVIDIA / PowerPlan cards
    public bool IsWideCard { get; set; }

    public TweakActionKind Kind { get; set; } = TweakActionKind.Registry;
    public List<RegistryOp> RegistryOps { get; set; } = new();
    public string? EnableCommand { get; set; }
    public string? DisableCommand { get; set; }
    public Func<bool>? CustomCheck { get; set; }
    public Func<bool, (bool ok, string msg)>? CustomApply { get; set; }
    public string? IconGeometry { get; set; }
    public bool RequireRestart { get; set; }
    public bool IsRisky { get; set; }
    public string GroupName { get; set; } = "";
    public string SectionTitle { get; set; } = "";
}

public class TweakGroup : ObservableObject
{
    private bool _isExpanded = true;
    private bool _isVisible = true;
    private bool _masterOn;
    private string _countText = "0 / 0";

    public string Title { get; set; } = "";
    public string Subtitle { get; set; } = "";
    public string IconGeometry { get; set; } = "";
    public bool HideHeaderCard { get; set; }
    public bool IsProfileCardGroup { get; set; }
    public bool ShowClearAllInsteadOfSelectAll { get; set; }
    public ObservableCollection<TweakItem> Items { get; set; } = new();

    public bool IsExpanded
    {
        get => _isExpanded;
        set => SetProperty(ref _isExpanded, value);
    }

    public bool IsVisible
    {
        get => _isVisible;
        set => SetProperty(ref _isVisible, value);
    }

    public bool MasterOn
    {
        get => _masterOn;
        set => SetProperty(ref _masterOn, value);
    }

    public string CountText
    {
        get => _countText;
        set => SetProperty(ref _countText, value);
    }

    public void RefreshStats()
    {
        int total = Items.Count;
        int on = Items.Count(i => i.IsAppliedOnMachine);
        int selected = Items.Count(i => i.IsEnabled);
        CountText = $"{on} / {total}";
        MasterOn = total > 0 && selected == total;
    }
}

public class TweakSection : ObservableObject
{
    private bool _isVisible = true;
    public string Badge { get; set; } = "01";
    public string Title { get; set; } = "";
    public string Subtitle { get; set; } = "";
    public string StatusLabel { get; set; } = "";
    public bool ShowSelectButton { get; set; } = true;
    public string SelectButtonText { get; set; } = "Select all";
    public ObservableCollection<TweakGroup> Groups { get; set; } = new();

    public bool IsVisible
    {
        get => _isVisible;
        set => SetProperty(ref _isVisible, value);
    }

    public int AppliedCount => Groups.SelectMany(g => g.Items).Count(i => i.IsAppliedOnMachine);
    public int TotalCount => Groups.SelectMany(g => g.Items).Count();
    public string StatusCountText => $"{AppliedCount}/{TotalCount}";
}

public class TweakPageModel : ObservableObject
{
    public string NavId { get; set; } = "";
    public string Eyebrow { get; set; } = "TWEAKS 01";
    public string Title { get; set; } = "";
    public ObservableCollection<TweakSection> Sections { get; set; } = new();

    public int TotalApplied => Sections.SelectMany(s => s.Groups).SelectMany(g => g.Items).Count(i => i.IsAppliedOnMachine);
    public int TotalSelected => Sections.SelectMany(s => s.Groups).SelectMany(g => g.Items).Count(i => i.IsEnabled);
    public int TotalCount => Sections.SelectMany(s => s.Groups).SelectMany(g => g.Items).Count();
}

public class CleanupItem : ObservableObject
{
    private bool _isEnabled;
    private long _sizeBytes;
    private string _sizeText = "0 B";

    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";

    public bool IsEnabled
    {
        get => _isEnabled;
        set => SetProperty(ref _isEnabled, value);
    }

    public long SizeBytes
    {
        get => _sizeBytes;
        set
        {
            if (SetProperty(ref _sizeBytes, value))
                SizeText = FormatBytes(value);
        }
    }

    public string SizeText
    {
        get => _sizeText;
        set => SetProperty(ref _sizeText, value);
    }

    public static string FormatBytes(long bytes)
    {
        if (bytes <= 0) return "0 B";
        string[] units = { "B", "KB", "MB", "GB", "TB" };
        double val = bytes;
        int idx = 0;
        while (val >= 1024 && idx < units.Length - 1)
        {
            val /= 1024;
            idx++;
        }
        return idx >= 3 ? $"{val:0.0} {units[idx]}" : $"{val:0} {units[idx]}";
    }
}

public class LogEntry
{
    public string Timestamp { get; set; } = "";
    public string Message { get; set; } = "";
    public string Level { get; set; } = "INFO"; // OK | ALREADY | SKIP | FAIL | BOOST | INFO
    public string TagText { get; set; } = "INFO";
    public string TagFg { get; set; } = "#B2B6C4";
    public string TagBg { get; set; } = "#1A1D28";
    public string TagBorder { get; set; } = "#2C3042";
}
