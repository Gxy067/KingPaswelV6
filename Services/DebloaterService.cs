using System.Diagnostics;
using System.Text.Json;
using KingPaswel.Models;

namespace KingPaswel.Services;

public class BloatwareAppItem : ObservableObject
{
    private bool _isInstalled;
    private string _statusText = "ไม่พบในเครื่อง";
    private string _installedVersion = "";

    public string PackageName { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string Description { get; set; } = "";
    public string Category { get; set; } = "Windows";
    public bool SafeBatchRecommended { get; set; }
    public string StoreQuery { get; set; } = "";

    public bool IsInstalled
    {
        get => _isInstalled;
        set
        {
            if (SetProperty(ref _isInstalled, value))
            {
                OnPropertyChanged(nameof(StateBadge));
                OnPropertyChanged(nameof(StateColorHex));
            }
        }
    }

    public string StatusText
    {
        get => _statusText;
        set => SetProperty(ref _statusText, value);
    }

    public string InstalledVersion
    {
        get => _installedVersion;
        set => SetProperty(ref _installedVersion, value);
    }

    public string StateBadge => IsInstalled ? "INSTALLED" : "REMOVED";
    public string StateColorHex => IsInstalled ? "#FBBF24" : "#4ADE80";
}

/// <summary>
/// Scans, removes, and restores preinstalled Windows UWP bloatware apps safely via PowerShell AppxPackage.
/// </summary>
public sealed class DebloaterService
{
    public static List<BloatwareAppItem> CreateCatalog() => new()
    {
        new() { PackageName = "Microsoft.549981C3F5F10", DisplayName = "Cortana", Description = "ผู้ช่วยเสียงรุ่นเก่าของ Windows", Category = "Assistant", SafeBatchRecommended = true, StoreQuery = "Cortana" },
        new() { PackageName = "Microsoft.BingNews", DisplayName = "Bing News", Description = "แอพข่าวที่ดึงข้อมูลเบื้องหลัง", Category = "News", SafeBatchRecommended = true, StoreQuery = "Microsoft News" },
        new() { PackageName = "Microsoft.BingWeather", DisplayName = "Bing Weather", Description = "แอพพยากรณ์อากาศติดเครื่อง", Category = "Widget", SafeBatchRecommended = true, StoreQuery = "MSN Weather" },
        new() { PackageName = "Microsoft.BingFinance", DisplayName = "Bing Finance", Description = "แอพหุ้นและการเงิน (Microsoft)", Category = "News", SafeBatchRecommended = true, StoreQuery = "Microsoft Money" },
        new() { PackageName = "Microsoft.BingSports", DisplayName = "Bing Sports", Description = "แอพข่าวกีฬา (Microsoft)", Category = "News", SafeBatchRecommended = true, StoreQuery = "Microsoft Sports" },
        new() { PackageName = "Clipchamp.Clipchamp", DisplayName = "Clipchamp", Description = "โปรแกรมตัดต่อวิดีโอออนไลน์ของ Microsoft", Category = "Media", SafeBatchRecommended = true, StoreQuery = "Clipchamp" },
        new() { PackageName = "Microsoft.MicrosoftSolitaireCollection", DisplayName = "Solitaire Collection", Description = "เกมไพ่แถมติดเครื่อง", Category = "Games", SafeBatchRecommended = true, StoreQuery = "Microsoft Solitaire Collection" },
        new() { PackageName = "Microsoft.WindowsFeedbackHub", DisplayName = "Feedback Hub", Description = "แอพส่งรายงานปัญหาให้ Microsoft", Category = "Telemetry", SafeBatchRecommended = true, StoreQuery = "Feedback Hub" },
        new() { PackageName = "Microsoft.Getstarted", DisplayName = "Microsoft Tips", Description = "แอพแนะนำการใช้งาน Windows", Category = "Help", SafeBatchRecommended = true, StoreQuery = "Microsoft Tips" },
        new() { PackageName = "Microsoft.GetHelp", DisplayName = "Get Help", Description = "แอพศูนย์ช่วยเหลือ Microsoft", Category = "Help", SafeBatchRecommended = true, StoreQuery = "Get Help" },
        new() { PackageName = "Microsoft.People", DisplayName = "Microsoft People", Description = "แอพสมุดรายชื่อเก่า", Category = "Social", SafeBatchRecommended = true, StoreQuery = "Microsoft People" },
        new() { PackageName = "Microsoft.WindowsMaps", DisplayName = "Windows Maps", Description = "แอพแผนที่ออฟไลน์", Category = "Travel", SafeBatchRecommended = true, StoreQuery = "Windows Maps" },
        new() { PackageName = "Microsoft.MixedReality.Portal", DisplayName = "Mixed Reality Portal", Description = "แอพ VR / Mixed Reality ที่ไม่ได้ใช้", Category = "VR", SafeBatchRecommended = true, StoreQuery = "Mixed Reality Portal" },
        new() { PackageName = "Microsoft.PowerAutomateDesktop", DisplayName = "Power Automate", Description = "แอพสคริปต์อัตโนมัติขนาดใหญ่", Category = "Utility", SafeBatchRecommended = true, StoreQuery = "Power Automate" },
        new() { PackageName = "Microsoft.MicrosoftOfficeHub", DisplayName = "Microsoft 365 Hub", Description = "ตัวเปิดโฆษณา Office 365 / Copilot", Category = "Office", SafeBatchRecommended = true, StoreQuery = "Microsoft 365" },
        new() { PackageName = "Microsoft.Todos", DisplayName = "Microsoft To Do", Description = "แอพจดรายการสิ่งที่ต้องทำ", Category = "Utility", SafeBatchRecommended = false, StoreQuery = "Microsoft To Do" },
        new() { PackageName = "Microsoft.ZuneVideo", DisplayName = "Movies & TV", Description = "โปรแกรมเล่นวิดีโอเก่า", Category = "Media", SafeBatchRecommended = true, StoreQuery = "Movies & TV" },
        new() { PackageName = "Microsoft.WindowsSoundRecorder", DisplayName = "Sound Recorder", Description = "โปรแกรมอัดเสียงพื้นฐาน", Category = "Media", SafeBatchRecommended = false, StoreQuery = "Windows Sound Recorder" },
        new() { PackageName = "Microsoft.YourPhone", DisplayName = "Phone Link", Description = "เชื่อมมือถือ Android/iOS (รันเบื้องหลัง)", Category = "Social", SafeBatchRecommended = false, StoreQuery = "Phone Link" },
        new() { PackageName = "Microsoft.WindowsCommunicationsApps", DisplayName = "Mail & Calendar", Description = "แอพอีเมล/ปฏิทินรุ่นเก่า", Category = "Office", SafeBatchRecommended = false, StoreQuery = "Mail and Calendar" },
        new() { PackageName = "MicrosoftCorporationII.QuickAssist", DisplayName = "Quick Assist", Description = "แอพควบคุมระยะไกลของ Microsoft", Category = "Utility", SafeBatchRecommended = false, StoreQuery = "Quick Assist" },
        new() { PackageName = "Microsoft.XboxGamingOverlay", DisplayName = "Xbox Game Bar", Description = "โอเวอร์เลย์ Win+G (ปิดได้ถ้าไม่ใช้อัดจอ/FPS)", Category = "Xbox", SafeBatchRecommended = false, StoreQuery = "Xbox Game Bar" },
        new() { PackageName = "Microsoft.GamingApp", DisplayName = "Xbox App", Description = "แอพ Xbox PC Game Pass", Category = "Xbox", SafeBatchRecommended = false, StoreQuery = "Xbox" },
        new() { PackageName = "MSTeams", DisplayName = "Microsoft Teams (Personal)", Description = "แอพแชท Teams ส่วนตัวที่รันตอนเปิดเครื่อง", Category = "Social", SafeBatchRecommended = true, StoreQuery = "Microsoft Teams" }
    };

    public Task<List<BloatwareAppItem>> ScanInstalledAsync()
    {
        return Task.Run(() =>
        {
            var catalog = CreateCatalog();
            try
            {
                string script = "Get-AppxPackage | Select-Object Name,Version | ConvertTo-Json -Compress";
                var (code, stdout, _) = RunPowerShell(script, 15000);
                if (code == 0 && !string.IsNullOrWhiteSpace(stdout))
                {
                    var installed = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    using var doc = JsonDocument.Parse(stdout);
                    if (doc.RootElement.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var el in doc.RootElement.EnumerateArray())
                        {
                            string n = el.TryGetProperty("Name", out var np) ? (np.GetString() ?? "") : "";
                            string v = el.TryGetProperty("Version", out var vp) ? (vp.GetString() ?? "") : "";
                            if (!string.IsNullOrEmpty(n)) installed[n] = v;
                        }
                    }
                    else if (doc.RootElement.ValueKind == JsonValueKind.Object)
                    {
                        string n = doc.RootElement.TryGetProperty("Name", out var np) ? (np.GetString() ?? "") : "";
                        string v = doc.RootElement.TryGetProperty("Version", out var vp) ? (vp.GetString() ?? "") : "";
                        if (!string.IsNullOrEmpty(n)) installed[n] = v;
                    }

                    foreach (var item in catalog)
                    {
                        if (installed.TryGetValue(item.PackageName, out var ver))
                        {
                            item.IsInstalled = true;
                            item.InstalledVersion = ver;
                            item.StatusText = $"v{ver}";
                        }
                        else
                        {
                            item.IsInstalled = false;
                            item.StatusText = "ถอนออกแล้ว / ไม่ได้ติดตั้ง";
                        }
                    }
                }
            }
            catch { }

            return catalog.OrderByDescending(i => i.IsInstalled).ThenBy(i => i.DisplayName).ToList();
        });
    }

    public Task<(bool ok, string msg)> RemoveAppAsync(BloatwareAppItem item)
    {
        return Task.Run(() =>
        {
            string safe = item.PackageName.Replace("'", "");
            string script = $"$p = Get-AppxPackage -Name '{safe}' -ErrorAction SilentlyContinue; if ($p) {{ $p | Remove-AppxPackage -ErrorAction Stop; 'REMOVED' }} else {{ 'MISSING' }}";
            var (code, stdout, stderr) = RunPowerShell(script, 30000);
            if (code == 0 && (stdout.Contains("REMOVED") || stdout.Contains("MISSING")))
            {
                item.IsInstalled = false;
                item.StatusText = "ถอนออกแล้ว (คืนพื้นที่สำเร็จ)";
                return (true, $"ถอน {item.DisplayName} เรียบร้อยแล้ว");
            }
            return (false, $"ถอน {item.DisplayName} ไม่สำเร็จ: {FirstLine(stderr)}");
        });
    }

    public Task<(bool ok, string msg)> ReinstallAppAsync(BloatwareAppItem item)
    {
        return Task.Run(() =>
        {
            string safe = item.PackageName.Replace("'", "");
            // Try re-registering from staged AllUsers package first (instant & offline)
            string script =
                $"$p = Get-AppxPackage -AllUsers -Name '{safe}' -ErrorAction SilentlyContinue | Select-Object -First 1; " +
                "if ($p -and $p.InstallLocation) { " +
                "  Add-AppxPackage -DisableDevelopmentMode -Register \"$($p.InstallLocation)\\AppXManifest.xml\" -ErrorAction Stop; " +
                "  'REGISTERED' " +
                "} else { 'NOT_STAGED' }";

            var (code, stdout, stderr) = RunPowerShell(script, 30000);
            if (code == 0 && stdout.Contains("REGISTERED"))
            {
                item.IsInstalled = true;
                item.StatusText = "ติดตั้งกลับเรียบร้อยแล้ว";
                return (true, $"ติดตั้ง {item.DisplayName} กลับเรียบร้อยแล้ว");
            }

            // Fallback: open Microsoft Store search so user can reinstall with 1 click
            if (!string.IsNullOrWhiteSpace(item.StoreQuery))
            {
                try
                {
                    string q = Uri.EscapeDataString(item.StoreQuery);
                    Process.Start(new ProcessStartInfo($"ms-windows-store://search/?query={q}") { UseShellExecute = true });
                    return (false, $"ไม่พบแพ็กเกจเดิมในเครื่อง — เปิด Microsoft Store ให้ค้นหา '{item.DisplayName}' แล้ว");
                }
                catch { }
            }
            return (false, $"ติดตั้งกลับไม่สำเร็จ: {FirstLine(stderr)}");
        });
    }

    private static (int code, string stdout, string stderr) RunPowerShell(string script, int timeoutMs)
    {
        var psi = new ProcessStartInfo("powershell.exe",
            $"-NoProfile -NonInteractive -ExecutionPolicy Bypass -Command \"{script}\"")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        using var p = Process.Start(psi);
        if (p == null) return (-1, "", "ไม่สามารถเริ่ม PowerShell ได้");
        string stdout = p.StandardOutput.ReadToEnd();
        string stderr = p.StandardError.ReadToEnd();
        p.WaitForExit(timeoutMs);
        return (p.ExitCode, stdout.Trim(), stderr.Trim());
    }

    private static string FirstLine(string s)
    {
        if (string.IsNullOrWhiteSpace(s)) return "Unknown error";
        var line = s.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? s;
        return line.Length > 110 ? line[..110] + "..." : line;
    }
}
