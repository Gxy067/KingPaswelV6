using System.Diagnostics;

namespace KingPaswel.Services;

/// <summary>
/// Registers/removes a Windows Task Scheduler logon task (HIGHEST privileges, --minimized)
/// so KingPaswel starts silently into System Tray without UAC prompts and restores Timer 0.5 ms.
/// </summary>
public class StartupTaskService
{
    public const string TaskName = "KingPaswelAutoStart";

    public bool IsEnabled()
    {
        try
        {
            var psi = new ProcessStartInfo("schtasks", $"/Query /TN \"{TaskName}\"")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            using var p = Process.Start(psi);
            p?.WaitForExit(4000);
            return p?.ExitCode == 0;
        }
        catch { return false; }
    }

    public (bool ok, string msg) SetEnabled(bool enable)
    {
        if (!TweakEngine.IsAdministrator())
            return (false, "ต้องเปิดโปรแกรมแบบ Run as Administrator เพื่อตั้งค่า Auto-Start ระดับสูง");

        try
        {
            if (enable)
            {
                string? exe = Environment.ProcessPath;
                if (string.IsNullOrWhiteSpace(exe))
                    return (false, "ไม่พบ path ของ KingPaswel.exe");

                string args = $"/Create /F /SC ONLOGON /RL HIGHEST /TN \"{TaskName}\" /TR \"\\\"{exe}\\\" --minimized\"";
                var (code, stdout, stderr) = RunSchtasks(args);
                if (code == 0)
                    return (true, "เปิด Auto Run on Windows Startup แล้ว (เริ่มแบบเงียบลง System Tray)");
                return (false, $"ตั้งค่าไม่สำเร็จ: {(string.IsNullOrWhiteSpace(stderr) ? stdout : stderr)}");
            }
            else
            {
                if (!IsEnabled())
                    return (true, "ปิด Auto Run on Windows Startup แล้ว");
                var (code, stdout, stderr) = RunSchtasks($"/Delete /F /TN \"{TaskName}\"");
                if (code == 0)
                    return (true, "ปิด Auto Run on Windows Startup แล้ว");
                return (false, $"ลบ Task ไม่สำเร็จ: {(string.IsNullOrWhiteSpace(stderr) ? stdout : stderr)}");
            }
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    private static (int code, string stdout, string stderr) RunSchtasks(string args)
    {
        var psi = new ProcessStartInfo("schtasks", args)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        using var p = Process.Start(psi);
        if (p == null) return (-1, "", "เริ่ม schtasks ไม่ได้");
        string stdout = p.StandardOutput.ReadToEnd().Trim();
        string stderr = p.StandardError.ReadToEnd().Trim();
        p.WaitForExit(6000);
        return (p.ExitCode, stdout, stderr);
    }
}
