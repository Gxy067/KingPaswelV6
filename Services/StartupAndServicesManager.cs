using System.Diagnostics;
using KingPaswel.Models;
using Microsoft.Win32;

namespace KingPaswel.Services;

public class StartupAppItem : ObservableObject
{
    private bool _isEnabled;

    public string Name { get; set; } = "";
    public string Command { get; set; } = "";
    public string Scope { get; set; } = "Current User";
    public RegistryHive Hive { get; set; } = RegistryHive.CurrentUser;

    public bool IsEnabled
    {
        get => _isEnabled;
        set => SetProperty(ref _isEnabled, value);
    }
}

public class WindowsServiceItem : ObservableObject
{
    private bool _isEnabled;
    private string _statusText = "Unknown";

    public string ServiceName { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string DescriptionTh { get; set; } = "";
    public string DescriptionEn { get; set; } = "";
    public int DefaultStart { get; set; } = 3; // Manual

    public string Description => AppSettingsService.IsEnglish ? DescriptionEn : DescriptionTh;

    public bool IsEnabled
    {
        get => _isEnabled;
        set => SetProperty(ref _isEnabled, value);
    }

    public string StatusText
    {
        get => _statusText;
        set => SetProperty(ref _statusText, value);
    }
}

/// <summary>
/// Manages Windows Startup Apps (via StartupApproved\Run binary flag) and optional background Services.
/// </summary>
public sealed class StartupAndServicesManager
{
    private const string RunSubKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run";
    private const string ApprovedSubKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";

    private static readonly (string svc, string name, string th, string en, int defStart)[] CuratedServices =
    {
        ("DiagTrack", "Connected User Experiences & Telemetry", "ปิดบริการส่งข้อมูลการใช้งานให้ Microsoft", "Windows telemetry & diagnostics upload", 2),
        ("SysMain", "SysMain (Superfetch)", "ลดการใช้ดิสก์/RAM บน SSD หรือเครื่องเล่นเกม", "Prefetching service (often disabled on SSD)", 2),
        ("WSearch", "Windows Search", "ปิดตัวทำดัชนีค้นหาไฟล์เพื่อลด I/O ดิสก์", "File indexing service (reduces disk I/O)", 2),
        ("MapsBroker", "Downloaded Maps Manager", "ปิดบริการอัปเดตแผนที่ออฟไลน์", "Offline maps background manager", 2),
        ("Fax", "Fax Service", "ปิดบริการแฟกซ์ที่ไม่ได้ใช้งาน", "Legacy fax background service", 3),
        ("XblAuthManager", "Xbox Live Auth Manager", "บริการล็อกอิน Xbox (ปิดได้ถ้าไม่เล่นเกม Xbox/Store)", "Xbox sign-in (keep if using Game Pass)", 3),
        ("XblGameSave", "Xbox Live Game Save", "ซิงก์เซฟเกม Xbox Live เบื้องหลัง", "Xbox cloud save sync service", 3),
        ("XboxNetApiSvc", "Xbox Live Networking", "บริการเครือข่าย Xbox Live", "Xbox Live networking helper", 3),
        ("Spooler", "Print Spooler", "บริการเครื่องพิมพ์ (ปิดได้ถ้าไม่มีเครื่องพิมพ์)", "Printer queue (keep if you print)", 2),
        ("bthserv", "Bluetooth Support Service", "บริการบลูทูธ (ปิดได้ถ้าไม่ใช้หูฟัง/เมาส์บลูทูธ)", "Bluetooth stack (keep if using BT devices)", 3),
        ("RemoteRegistry", "Remote Registry", "ปิดการแก้ไขรีจิสทรีจากระยะไกล (ปลอดภัยขึ้น)", "Allow remote registry edits (safer OFF)", 4),
        ("WerSvc", "Windows Error Reporting", "ปิดการส่งรายงานแครชไปยัง Microsoft", "Crash report uploader service", 3),
        ("RetailDemo", "Retail Demo Service", "ปิดบริการโหมดสาธิตหน้าร้าน", "Store demo mode service", 3),
        ("wisvc", "Windows Insider Service", "ปิดบริการทดลอง Windows Insider", "Windows Insider telemetry service", 3),
        ("DPS", "Diagnostic Policy Service", "บริการวิเคราะห์ปัญหา Windows เบื้องหลัง", "Background diagnostic policy engine", 2),
        ("PcaSvc", "Program Compatibility Assistant", "บริการตรวจสอบความเข้ากันได้โปรแกรมเก่า", "Legacy app compatibility checker", 3)
    };

    public List<StartupAppItem> LoadStartupApps()
    {
        var list = new List<StartupAppItem>();
        ReadRunHive(RegistryHive.CurrentUser, "Current User", list);
        ReadRunHive(RegistryHive.LocalMachine, "All Users (HKLM)", list);
        return list.OrderBy(a => a.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static void ReadRunHive(RegistryHive hive, string scope, List<StartupAppItem> target)
    {
        try
        {
            using var root = RegistryKey.OpenBaseKey(hive, Environment.Is64BitOperatingSystem ? RegistryView.Registry64 : RegistryView.Default);
            using var runKey = root.OpenSubKey(RunSubKey, false);
            if (runKey == null) return;
            using var appKey = root.OpenSubKey(ApprovedSubKey, false);

            foreach (var name in runKey.GetValueNames())
            {
                if (string.IsNullOrWhiteSpace(name)) continue;
                string cmd = runKey.GetValue(name)?.ToString() ?? "";
                bool enabled = true;
                if (appKey?.GetValue(name) is byte[] bytes && bytes.Length >= 1)
                {
                    // Even first byte (0x02 / 0x06) = Enabled; Odd (0x03 / 0x07) = Disabled
                    enabled = (bytes[0] & 0x01) == 0;
                }
                target.Add(new StartupAppItem
                {
                    Name = name,
                    Command = cmd,
                    Scope = scope,
                    Hive = hive,
                    IsEnabled = enabled
                });
            }
        }
        catch { }
    }

    public (bool ok, string msg) SetStartupAppEnabled(StartupAppItem item, bool enabled)
    {
        try
        {
            using var root = RegistryKey.OpenBaseKey(item.Hive, Environment.Is64BitOperatingSystem ? RegistryView.Registry64 : RegistryView.Default);
            using var key = root.CreateSubKey(ApprovedSubKey, true);
            if (key == null) return (false, "เปิด StartupApproved ไม่ได้");

            // Standard Windows 10/11 StartupApproved binary format (12 bytes)
            byte[] data = new byte[12];
            data[0] = enabled ? (byte)0x02 : (byte)0x03;
            key.SetValue(item.Name, data, RegistryValueKind.Binary);
            item.IsEnabled = enabled;
            return (true, $"{(enabled ? "เปิด" : "ปิด")} Startup App: {item.Name}");
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException || ex is System.Security.SecurityException)
        {
            return (false, "ต้องเปิดโปรแกรมแบบ Run as Administrator สำหรับ All Users (HKLM)");
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    public List<WindowsServiceItem> LoadServices()
    {
        var list = new List<WindowsServiceItem>();
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, Environment.Is64BitOperatingSystem ? RegistryView.Registry64 : RegistryView.Default);
        foreach (var (svc, name, th, en, defStart) in CuratedServices)
        {
            try
            {
                using var k = root.OpenSubKey($@"SYSTEM\CurrentControlSet\Services\{svc}", false);
                if (k == null) continue;
                int startVal = k.GetValue("Start") is int iv ? iv : defStart;
                bool enabled = startVal != 4;
                string status = startVal switch
                {
                    2 => "Auto",
                    3 => "Manual",
                    4 => "Disabled",
                    _ => $"Start={startVal}"
                };
                list.Add(new WindowsServiceItem
                {
                    ServiceName = svc,
                    DisplayName = name,
                    DescriptionTh = th,
                    DescriptionEn = en,
                    DefaultStart = defStart,
                    IsEnabled = enabled,
                    StatusText = status
                });
            }
            catch { }
        }
        return list;
    }

    public (bool ok, string msg) SetServiceEnabled(WindowsServiceItem svc, bool enabled)
    {
        try
        {
            string startMode = enabled ? (svc.DefaultStart == 2 ? "auto" : "demand") : "disabled";
            var r = RunCmd($"sc config \"{svc.ServiceName}\" start= {startMode}");
            if (!r.ok)
                return (false, $"เปลี่ยนเซอร์วิส {svc.ServiceName} ไม่สำเร็จ (ต้องเปิดแบบ Run as Admin)");

            if (!enabled)
                RunCmd($"sc stop \"{svc.ServiceName}\"");

            svc.IsEnabled = enabled;
            svc.StatusText = enabled ? (svc.DefaultStart == 2 ? "Auto" : "Manual") : "Disabled";
            return (true, $"{(enabled ? "เปิด" : "ปิด")} Service: {svc.DisplayName} ({svc.StatusText})");
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    private static (bool ok, string msg) RunCmd(string cmd)
    {
        try
        {
            var psi = new ProcessStartInfo("cmd.exe", $"/c {cmd}")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            using var p = Process.Start(psi);
            if (p == null) return (false, "เริ่มคำสั่งไม่ได้");
            string stdout = p.StandardOutput.ReadToEnd();
            string stderr = p.StandardError.ReadToEnd();
            p.WaitForExit(6000);
            return p.ExitCode == 0
                ? (true, stdout.Trim())
                : (false, string.IsNullOrWhiteSpace(stderr) ? stdout.Trim() : stderr.Trim());
        }
        catch (Exception ex) { return (false, ex.Message); }
    }
}
