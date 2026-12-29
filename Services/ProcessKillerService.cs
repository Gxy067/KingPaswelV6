using System.Diagnostics;
using System.IO;
using KingPaswel.Models;

namespace KingPaswel.Services;

public class BgProcessGroupItem : ObservableObject
{
    private bool _isSelected;
    public string ProcessName { get; set; } = "";
    public string FriendlyName { get; set; } = "";
    public int InstanceCount { get; set; }
    public long RamMb { get; set; }
    public string? ExecutablePath { get; set; }
    public bool IsRecommendedTarget { get; set; }

    public string RamText => $"{RamMb:N0} MB";
    public string MetaText => $"{ProcessName}.exe · {InstanceCount} process{(InstanceCount > 1 ? "es" : "")}{(IsRecommendedTarget ? " · แนะนำปิด" : "")}";

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }
}

/// <summary>
/// Safely lists heavy non-critical background apps so gamers can close them in one click
/// and optionally relaunch them after gaming ends.
/// </summary>
public class ProcessKillerService
{
    private static readonly Dictionary<string, string> KnownTargets = new(StringComparer.OrdinalIgnoreCase)
    {
        ["chrome"] = "Google Chrome",
        ["msedge"] = "Microsoft Edge",
        ["brave"] = "Brave Browser",
        ["firefox"] = "Mozilla Firefox",
        ["opera"] = "Opera Browser",
        ["OneDrive"] = "Microsoft OneDrive",
        ["Teams"] = "Microsoft Teams",
        ["ms-teams"] = "Microsoft Teams",
        ["Spotify"] = "Spotify",
        ["EpicGamesLauncher"] = "Epic Games Launcher",
        ["EpicWebHelper"] = "Epic WebHelper",
        ["steamwebhelper"] = "Steam WebHelper",
        ["Discord"] = "Discord",
        ["YourPhone"] = "Phone Link",
        ["PhoneExperienceHost"] = "Phone Link",
        ["Widgets"] = "Windows Widgets",
        ["Cortana"] = "Cortana",
        ["Skype"] = "Skype",
        ["Zoom"] = "Zoom",
        ["Slack"] = "Slack",
        ["Telegram"] = "Telegram",
        ["Line"] = "LINE",
        ["Overwolf"] = "Overwolf",
        ["RazerCentralService"] = "Razer Central",
        ["Battle.net"] = "Battle.net",
        ["EADesktop"] = "EA App",
        ["upc"] = "Ubisoft Connect",
        ["qbittorrent"] = "qBittorrent",
    };

    private static readonly HashSet<string> ProtectedNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "System", "Idle", "Registry", "Memory Compression", "MemCompression", "Secure System", "LsaIso",
        "smss", "csrss", "wininit", "services", "lsass", "svchost",
        "winlogon", "fontdrvhost", "dwm", "explorer", "taskmgr", "sihost", "ctfmon", "audiodg",
        "SearchHost", "StartMenuExperienceHost", "ShellExperienceHost", "RuntimeBroker",
        "conhost", "powershell", "pwsh", "cmd", "KingPaswel", "MsMpEng", "SecurityHealthService",
        "Antigravity", "Code", "devenv", "dotnet", "vgc", "vgtray", "EasyAntiCheat", "BEService",
        "language_server", "language_server_windows_x64"
    };

    private readonly List<(string friendly, string path)> _lastKilled = new();
    public int LastKilledCount => _lastKilled.Count;

    public List<BgProcessGroupItem> ScanBackgroundApps(bool preselectDefault = true)
    {
        int myPid = Environment.ProcessId;
        var map = new Dictionary<string, BgProcessGroupItem>(StringComparer.OrdinalIgnoreCase);

        foreach (var p in Process.GetProcesses())
        {
            try
            {
                if (p.Id == myPid) continue;
                string name = p.ProcessName;
                if (ProtectedNames.Contains(name)) continue;

                bool isKnown = KnownTargets.TryGetValue(name, out var friendly);
                long ramMb = p.WorkingSet64 / (1024 * 1024);

                // Show all known background apps (>= 10 MB) OR unknown apps consuming >= 120 MB
                if (!isKnown && ramMb < 120) continue;
                if (isKnown && ramMb < 5) continue;

                if (!map.TryGetValue(name, out var grp))
                {
                    string? exe = null;
                    try { exe = p.MainModule?.FileName; } catch { }
                    grp = new BgProcessGroupItem
                    {
                        ProcessName = name,
                        FriendlyName = isKnown ? friendly! : name,
                        ExecutablePath = exe,
                        IsRecommendedTarget = isKnown && !name.Equals("Discord", StringComparison.OrdinalIgnoreCase)
                            && !name.Equals("steamwebhelper", StringComparison.OrdinalIgnoreCase),
                        IsSelected = preselectDefault && isKnown
                            && !name.Equals("Discord", StringComparison.OrdinalIgnoreCase)
                            && !name.Equals("steamwebhelper", StringComparison.OrdinalIgnoreCase)
                    };
                    map[name] = grp;
                }

                grp.InstanceCount++;
                grp.RamMb += ramMb;
                if (string.IsNullOrEmpty(grp.ExecutablePath))
                {
                    try { grp.ExecutablePath = p.MainModule?.FileName; } catch { }
                }
            }
            catch { }
        }

        return map.Values
            .OrderByDescending(g => g.IsRecommendedTarget)
            .ThenByDescending(g => g.RamMb)
            .ToList();
    }

    public (int killedApps, long freedMb, List<string> logs) KillSelected(IReadOnlyList<BgProcessGroupItem> targets)
    {
        var logs = new List<string>();
        int killedApps = 0;
        long freedMb = 0;
        _lastKilled.Clear();

        foreach (var item in targets)
        {
            if (ProtectedNames.Contains(item.ProcessName)) continue;
            var procs = Process.GetProcessesByName(item.ProcessName);
            int closedPids = 0;
            string? capturedExe = item.ExecutablePath;

            foreach (var p in procs)
            {
                try
                {
                    if (string.IsNullOrEmpty(capturedExe))
                    {
                        try { capturedExe = p.MainModule?.FileName; } catch { }
                    }
                    long mb = p.WorkingSet64 / (1024 * 1024);
                    p.Kill(entireProcessTree: false);
                    p.WaitForExit(1500);
                    freedMb += mb;
                    closedPids++;
                }
                catch { }
            }

            if (closedPids > 0)
            {
                killedApps++;
                if (!string.IsNullOrWhiteSpace(capturedExe) && File.Exists(capturedExe))
                    _lastKilled.Add((item.FriendlyName, capturedExe));
                logs.Add($"ปิด {item.FriendlyName} ({closedPids} process) · คืนแรม ~{item.RamMb:N0} MB");
            }
        }

        return (killedApps, freedMb, logs);
    }

    public (int relaunched, List<string> logs) RelaunchLastKilled()
    {
        var logs = new List<string>();
        int ok = 0;
        foreach (var (friendly, path) in _lastKilled.ToList())
        {
            try
            {
                if (File.Exists(path))
                {
                    Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
                    ok++;
                    logs.Add($"เปิดกลับแล้ว: {friendly}");
                }
            }
            catch (Exception ex)
            {
                logs.Add($"เปิดกลับไม่สำเร็จ ({friendly}): {ex.Message}");
            }
        }
        _lastKilled.Clear();
        return (ok, logs);
    }
}
