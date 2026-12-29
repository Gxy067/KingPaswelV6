using System.Diagnostics;
using System.Management;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace KingPaswel.Services;

public class DriverAuditItem
{
    public string Category { get; set; } = "";
    public string DeviceName { get; set; } = "";
    public string Version { get; set; } = "";
    public string Provider { get; set; } = "";
    public string DateText { get; set; } = "";
    public string StatusNote { get; set; } = "OK";
    public bool IsOutdated { get; set; }
    public string StatusColor => IsOutdated ? "#FBBF24" : "#4ADE80";
}

/// <summary>
/// Inspects key gaming drivers (GPU, LAN, Audio, USB) via WMI,
/// controls USB Selective Suspend &amp; Audio low-latency settings,
/// and measures real-time Mouse/USB Polling Rate (Hz).
/// </summary>
public class DriverLatencyService
{
    private readonly Queue<long> _moveTimestampsTicks = new();
    public double PeakHz { get; private set; }
    public double CurrentHz { get; private set; }

    public Task<List<DriverAuditItem>> ScanKeyDriversAsync() => Task.Run(() =>
    {
        var result = new List<DriverAuditItem>();
        try
        {
            using var searcher = new ManagementObjectSearcher(
                "SELECT DeviceClass, DeviceName, DriverVersion, DriverProviderName, DriverDate " +
                "FROM Win32_PnPSignedDriver " +
                "WHERE DeviceClass='DISPLAY' OR DeviceClass='NET' OR DeviceClass='MEDIA' OR DeviceClass='USB'");

            foreach (ManagementObject mo in searcher.Get())
            {
                string cls = (mo["DeviceClass"]?.ToString() ?? "").ToUpperInvariant();
                string name = mo["DeviceName"]?.ToString() ?? "";
                if (string.IsNullOrWhiteSpace(name)) continue;

                // Skip generic virtual miniports to keep table focused
                if (cls == "NET" && (name.Contains("WAN Miniport", StringComparison.OrdinalIgnoreCase) ||
                                     name.Contains("Kernel Debug", StringComparison.OrdinalIgnoreCase) ||
                                     name.Contains("Virtual WiFi", StringComparison.OrdinalIgnoreCase)))
                    continue;
                if (cls == "USB" && !name.Contains("Host Controller", StringComparison.OrdinalIgnoreCase) &&
                    !name.Contains("Root Hub", StringComparison.OrdinalIgnoreCase))
                    continue;

                string cat = cls switch
                {
                    "DISPLAY" => "GPU",
                    "NET" => "LAN / Wi-Fi",
                    "MEDIA" => "Audio",
                    "USB" => "USB",
                    _ => cls
                };

                string ver = mo["DriverVersion"]?.ToString() ?? "—";
                string prov = mo["DriverProviderName"]?.ToString() ?? "—";
                string dateRaw = mo["DriverDate"]?.ToString() ?? "";
                string dateTxt = "—";
                bool outdated = false;

                if (dateRaw.Length >= 8)
                {
                    try
                    {
                        var dt = ManagementDateTimeConverter.ToDateTime(dateRaw);
                        dateTxt = dt.ToString("yyyy-MM-dd");
                        outdated = (DateTime.Now - dt).TotalDays > 365 * 3 && cls == "DISPLAY";
                    }
                    catch { }
                }

                result.Add(new DriverAuditItem
                {
                    Category = cat,
                    DeviceName = name,
                    Version = ver,
                    Provider = prov,
                    DateText = dateTxt,
                    IsOutdated = outdated,
                    StatusNote = outdated
                        ? AppSettingsService.T("เก่า (>3 ปี)", "Outdated (>3y)")
                        : AppSettingsService.T("ปกติ", "OK")
                });
            }
        }
        catch { }

        return result
            .OrderBy(d => d.Category switch { "GPU" => 0, "LAN / Wi-Fi" => 1, "Audio" => 2, "USB" => 3, _ => 4 })
            .ThenBy(d => d.DeviceName)
            .Take(20)
            .ToList();
    });

    /// <summary>True when USB Selective Suspend is DISABLED (good for gaming — prevents mouse/headset drops).</summary>
    public bool IsUsbSelectiveSuspendDisabled()
    {
        try
        {
            var psi = new ProcessStartInfo("powercfg", "/q SCHEME_CURRENT 2a737441-1930-4402-8d77-b2bebba308a3 48e6b7a6-50f5-4782-a5d4-53bb8f07e226")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                CreateNoWindow = true
            };
            using var p = Process.Start(psi);
            string output = p?.StandardOutput.ReadToEnd() ?? "";
            p?.WaitForExit(3000);
            var m = Regex.Match(output, @"Current AC Power Setting Index:\s*0x([0-9a-fA-F]+)", RegexOptions.IgnoreCase);
            if (m.Success && int.TryParse(m.Groups[1].Value, System.Globalization.NumberStyles.HexNumber, null, out int val))
                return val == 0;
        }
        catch { }
        return false;
    }

    public (bool ok, string msg) SetUsbSelectiveSuspendDisabled(bool disable)
    {
        if (!TweakEngine.IsAdministrator())
            return (false, "ต้องใช้สิทธิ์ Administrator เพื่อแก้ค่า USB Selective Suspend");
        try
        {
            string val = disable ? "0" : "1";
            RunCmd($"powercfg /setacvalueindex SCHEME_CURRENT 2a737441-1930-4402-8d77-b2bebba308a3 48e6b7a6-50f5-4782-a5d4-53bb8f07e226 {val}");
            RunCmd($"powercfg /setdcvalueindex SCHEME_CURRENT 2a737441-1930-4402-8d77-b2bebba308a3 48e6b7a6-50f5-4782-a5d4-53bb8f07e226 {val}");
            RunCmd("powercfg /setactive SCHEME_CURRENT");
            return (true, disable
                ? "ปิด USB Selective Suspend แล้ว (ลดอาการเมาส์/หูฟังหลุดขณะเล่นเกม)"
                : "เปิด USB Selective Suspend กลับตามค่าเริ่มต้นแล้ว");
        }
        catch (Exception ex) { return (false, ex.Message); }
    }

    /// <summary>True when MMCSS Pro Audio low-latency profile is enabled.</summary>
    public bool IsAudioLowLatencyEnabled()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile\Tasks\Audio");
            var prio = key?.GetValue("Priority");
            var sched = key?.GetValue("Scheduling Category")?.ToString();
            return prio is int pv && pv >= 6 && string.Equals(sched, "High", StringComparison.OrdinalIgnoreCase);
        }
        catch { return false; }
    }

    public (bool ok, string msg) SetAudioLowLatencyEnabled(bool enable)
    {
        if (!TweakEngine.IsAdministrator())
            return (false, "ต้องใช้สิทธิ์ Administrator เพื่อแก้ค่า Audio Latency (MMCSS)");
        try
        {
            using var key = Registry.LocalMachine.CreateSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Multimedia\SystemProfile\Tasks\Audio");
            if (key == null) return (false, "เปิด Registry MMCSS Audio ไม่ได้");
            if (enable)
            {
                key.SetValue("Priority", 6, RegistryValueKind.DWord);
                key.SetValue("Scheduling Category", "High", RegistryValueKind.String);
                key.SetValue("SFIO Priority", "High", RegistryValueKind.String);
                key.SetValue("Latency Sensitive", "True", RegistryValueKind.String);
            }
            else
            {
                key.SetValue("Priority", 2, RegistryValueKind.DWord);
                key.SetValue("Scheduling Category", "Medium", RegistryValueKind.String);
                key.SetValue("SFIO Priority", "Normal", RegistryValueKind.String);
                key.DeleteValue("Latency Sensitive", false);
            }
            return (true, enable
                ? "เปิด MMCSS Audio Low-Latency แล้ว (ลดเสียงกระตุก / เสียงแตกใน FiveM)"
                : "คืนค่า MMCSS Audio กลับเป็นค่าเริ่มต้นแล้ว");
        }
        catch (Exception ex) { return (false, ex.Message); }
    }

    public void RecordMouseSample()
    {
        long now = Stopwatch.GetTimestamp();
        _moveTimestampsTicks.Enqueue(now);
        long window = Stopwatch.Frequency; // 1.0 second rolling window
        while (_moveTimestampsTicks.Count > 0 && (now - _moveTimestampsTicks.Peek()) > window)
            _moveTimestampsTicks.Dequeue();

        if (_moveTimestampsTicks.Count >= 4)
        {
            double spanSec = (now - _moveTimestampsTicks.Peek()) / (double)Stopwatch.Frequency;
            if (spanSec > 0.05)
            {
                CurrentHz = (_moveTimestampsTicks.Count - 1) / spanSec;
                if (CurrentHz > PeakHz) PeakHz = CurrentHz;
            }
        }
    }

    public void ResetPollingMeter()
    {
        _moveTimestampsTicks.Clear();
        CurrentHz = 0;
        PeakHz = 0;
    }

    private static void RunCmd(string cmd)
    {
        var psi = new ProcessStartInfo("cmd.exe", $"/c {cmd}")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        using var p = Process.Start(psi);
        p?.WaitForExit(5000);
    }
}
