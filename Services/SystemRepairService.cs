using System.Diagnostics;

namespace KingPaswel.Services;

public class RepairActionSpec
{
    public string Id { get; set; } = "";
    public string TitleTh { get; set; } = "";
    public string TitleEn { get; set; } = "";
    public string DescTh { get; set; } = "";
    public string DescEn { get; set; } = "";
    public bool RequiresAdmin { get; set; } = true;
    public bool SuggestRestart { get; set; }
    public string Badge { get; set; } = "REPAIR";
}

/// <summary>
/// Executes common Windows System Health Quick Repair actions with live streamed output.
/// </summary>
public sealed class SystemRepairService
{
    public static readonly IReadOnlyList<RepairActionSpec> Actions = new List<RepairActionSpec>
    {
        new()
        {
            Id = "sfc",
            TitleTh = "SFC /scannow (ซ่อมไฟล์ระบบ Windows)",
            TitleEn = "SFC /scannow (Repair System Files)",
            DescTh = "ตรวจสอบและซ่อมไฟล์ระบบที่เสียหายหรือหายไป (ใช้เวลา ~2–5 นาที)",
            DescEn = "Scans and repairs corrupted or missing protected Windows system files (~2–5 min)",
            RequiresAdmin = true,
            Badge = "SYSTEM"
        },
        new()
        {
            Id = "dism",
            TitleTh = "DISM /RestoreHealth (ซ่อม Windows Image)",
            TitleEn = "DISM /RestoreHealth (Repair Component Store)",
            DescTh = "ซ่อมแซมฐานข้อมูลแพ็กเกจ Windows ผ่าน Windows Update ก่อนรัน SFC",
            DescEn = "Repairs the Windows component store via Windows Update before running SFC",
            RequiresAdmin = true,
            Badge = "IMAGE"
        },
        new()
        {
            Id = "netreset",
            TitleTh = "Network Stack Reset (Winsock & IP Reset)",
            TitleEn = "Network Stack Reset (Winsock & IP Reset)",
            DescTh = "รีเซ็ต Winsock, TCP/IP stack และล้าง DNS cache (แก้เน็ตหลุด/ปิงเพี้ยน · แนะนำรีสตาร์ต)",
            DescEn = "Resets Winsock, TCP/IP stack, and flushes DNS cache (fixes drops/lag · restart advised)",
            RequiresAdmin = true,
            SuggestRestart = true,
            Badge = "NETWORK"
        },
        new()
        {
            Id = "iprenew",
            TitleTh = "Flush DNS & Renew IP Address",
            TitleEn = "Flush DNS & Renew IP Address",
            DescTh = "ล้างแคช DNS และขอ IP ใหม่จากเราเตอร์ทันทีโดยไม่ต้องรีสตาร์ตเครื่อง",
            DescEn = "Flushes DNS resolver cache and renews DHCP lease immediately",
            RequiresAdmin = true,
            Badge = "DHCP"
        },
        new()
        {
            Id = "explorer",
            TitleTh = "Restart Windows Explorer",
            TitleEn = "Restart Windows Explorer",
            DescTh = "รีสตาร์ตแถบ Taskbar / Start Menu / หน้าเดสก์ท็อป แก้อาการค้างทันที",
            DescEn = "Restarts Taskbar, Start Menu, and desktop shell to clear UI freezes instantly",
            RequiresAdmin = false,
            Badge = "SHELL"
        }
    };

    public async Task<(bool ok, string summary)> RunActionAsync(string actionId, Action<string> onLine, CancellationToken ct)
    {
        if (actionId == "explorer")
        {
            return await Task.Run(() =>
            {
                try
                {
                    onLine("> Restarting explorer.exe...");
                    foreach (var proc in Process.GetProcessesByName("explorer"))
                    {
                        try { proc.Kill(); proc.WaitForExit(3000); } catch { }
                    }
                    Thread.Sleep(450);
                    Process.Start(new ProcessStartInfo("explorer.exe") { UseShellExecute = true });
                    onLine("> Windows Explorer restarted successfully.");
                    return (true, AppSettingsService.T("รีสตาร์ต Windows Explorer เรียบร้อยแล้ว", "Windows Explorer restarted successfully"));
                }
                catch (Exception ex)
                {
                    onLine($"ERROR: {ex.Message}");
                    return (false, ex.Message);
                }
            }, ct);
        }

        var spec = Actions.FirstOrDefault(a => a.Id == actionId);
        if (spec == null) return (false, "Unknown repair action");
        if (spec.RequiresAdmin && !TweakEngine.IsAdministrator())
        {
            string msg = AppSettingsService.T("ต้องเปิดโปรแกรมแบบ Run as Administrator เพื่อรันคำสั่งนี้", "Administrator privileges required for this repair");
            onLine($"ERROR: {msg}");
            return (false, msg);
        }

        string cmd = actionId switch
        {
            "sfc" => "sfc /scannow",
            "dism" => "DISM /Online /Cleanup-Image /RestoreHealth",
            "netreset" => "netsh winsock reset & netsh int ip reset & ipconfig /flushdns",
            "iprenew" => "ipconfig /flushdns & ipconfig /release & ipconfig /renew",
            _ => ""
        };
        if (string.IsNullOrEmpty(cmd)) return (false, "No command configured");

        return await RunStreamedCmdAsync(cmd, onLine, ct, spec.SuggestRestart);
    }

    private static async Task<(bool ok, string summary)> RunStreamedCmdAsync(string command, Action<string> onLine, CancellationToken ct, bool suggestRestart)
    {
        return await Task.Run(() =>
        {
            onLine($"> cmd /c {command}");
            var psi = new ProcessStartInfo("cmd.exe", $"/c {command}")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };

            using var p = new Process { StartInfo = psi };
            p.OutputDataReceived += (_, e) =>
            {
                if (!string.IsNullOrWhiteSpace(e.Data))
                    onLine(e.Data.Replace("\0", "").TrimEnd());
            };
            p.ErrorDataReceived += (_, e) =>
            {
                if (!string.IsNullOrWhiteSpace(e.Data))
                    onLine("[ERR] " + e.Data.Replace("\0", "").TrimEnd());
            };

            try
            {
                p.Start();
                p.BeginOutputReadLine();
                p.BeginErrorReadLine();

                while (!p.WaitForExit(200))
                {
                    if (ct.IsCancellationRequested)
                    {
                        try { p.Kill(entireProcessTree: true); } catch { }
                        onLine("> Cancelled by user.");
                        return (false, AppSettingsService.T("ยกเลิกคำสั่งแล้ว", "Repair cancelled"));
                    }
                }
                p.WaitForExit();
                bool ok = p.ExitCode == 0;
                string done = ok
                    ? (suggestRestart
                        ? AppSettingsService.T("ดำเนินการเสร็จสิ้น — แนะนำรีสตาร์ตเครื่องเพื่อให้มีผลสมบูรณ์", "Completed — please restart Windows to finalize")
                        : AppSettingsService.T("ดำเนินการเสร็จสิ้น (Exit Code 0)", "Completed successfully (Exit Code 0)"))
                    : AppSettingsService.T($"เสร็จสิ้นพร้อมรหัส {p.ExitCode} (ตรวจดูข้อความด้านบน)", $"Finished with exit code {p.ExitCode}");
                onLine($"> {done}");
                return (ok, done);
            }
            catch (Exception ex)
            {
                onLine($"ERROR: {ex.Message}");
                return (false, ex.Message);
            }
        }, ct);
    }
}
