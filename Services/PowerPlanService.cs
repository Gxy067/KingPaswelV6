using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;

namespace KingPaswel.Services;

public class PowerPlanEntry
{
    public string Guid { get; set; } = "";
    public string Name { get; set; } = "";
    public bool IsActive { get; set; }
    public string DisplayLabel => IsActive ? $"★ {Name} (Active)" : Name;
    public override string ToString() => DisplayLabel;
}

/// <summary>
/// Lists, activates, exports (.pow), imports (.pow), and safely deletes Windows Power Plans via powercfg.
/// </summary>
public sealed class PowerPlanService
{
    private static readonly Regex SchemeRegex = new(
        @"Power Scheme GUID:\s*([0-9a-fA-F]{8}-(?:[0-9a-fA-F]{4}-){3}[0-9a-fA-F]{12})\s*\((.+?)\)\s*(\*)?",
        RegexOptions.Compiled);

    private static readonly HashSet<string> BuiltInGuids = new(StringComparer.OrdinalIgnoreCase)
    {
        "381b4222-f694-41f0-9685-ff5bb260df2e", // Balanced
        "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c", // High performance
        "a1841308-3541-4fab-bc81-f71556f20b4a"  // Power saver
    };

    public List<PowerPlanEntry> ListPlans()
    {
        var list = new List<PowerPlanEntry>();
        try
        {
            var (_, stdout, _) = RunPowerCfg("/list");
            foreach (var raw in stdout.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var m = SchemeRegex.Match(raw);
                if (!m.Success) continue;
                list.Add(new PowerPlanEntry
                {
                    Guid = m.Groups[1].Value.Trim(),
                    Name = m.Groups[2].Value.Trim(),
                    IsActive = m.Groups[3].Success
                });
            }
        }
        catch { }
        return list.OrderByDescending(p => p.IsActive).ThenBy(p => p.Name).ToList();
    }

    public (bool ok, string msg) ExportPlan(PowerPlanEntry plan, string filePath)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(plan.Guid))
                return (false, AppSettingsService.T("ไม่พบ GUID ของแผนพลังงาน", "Invalid power plan GUID"));

            var (code, stdout, stderr) = RunPowerCfg($"/export \"{filePath}\" {plan.Guid}");
            if (code == 0 && File.Exists(filePath))
            {
                return (true, AppSettingsService.T(
                    $"ส่งออก '{plan.Name}' สำเร็จ -> {Path.GetFileName(filePath)}",
                    $"Exported '{plan.Name}' -> {Path.GetFileName(filePath)}"));
            }
            string err = string.IsNullOrWhiteSpace(stderr) ? stdout : stderr;
            return (false, AppSettingsService.T(
                $"ส่งออกไม่สำเร็จ (ต้องสิทธิ์ Admin): {err}",
                $"Export failed (Admin required): {err}"));
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    public (bool ok, string? newGuid, string msg) ImportPlan(string filePath, bool activateAfter = true)
    {
        try
        {
            if (!File.Exists(filePath))
                return (false, null, AppSettingsService.T("ไม่พบไฟล์ .pow", "File not found"));

            var (code, stdout, stderr) = RunPowerCfg($"/import \"{filePath}\"");
            if (code != 0)
            {
                string err = string.IsNullOrWhiteSpace(stderr) ? stdout : stderr;
                return (false, null, AppSettingsService.T(
                    $"นำเข้าไม่สำเร็จ (ต้องสิทธิ์ Admin): {err}",
                    $"Import failed (Admin required): {err}"));
            }

            var match = Regex.Match(stdout, @"[0-9a-fA-F]{8}-(?:[0-9a-fA-F]{4}-){3}[0-9a-fA-F]{12}");
            string? guid = match.Success ? match.Value : null;

            if (activateAfter && !string.IsNullOrWhiteSpace(guid))
                RunPowerCfg($"/setactive {guid}");

            return (true, guid, AppSettingsService.T(
                $"นำเข้า '{Path.GetFileName(filePath)}' สำเร็จ{(activateAfter && guid != null ? " และเปิดใช้งานทันทีแล้ว" : "")}",
                $"Imported '{Path.GetFileName(filePath)}'{(activateAfter && guid != null ? " and activated" : "")}"));
        }
        catch (Exception ex)
        {
            return (false, null, ex.Message);
        }
    }

    public (bool ok, string msg) ActivatePlan(PowerPlanEntry plan)
    {
        var (code, stdout, stderr) = RunPowerCfg($"/setactive {plan.Guid}");
        if (code == 0)
            return (true, AppSettingsService.T($"เปิดใช้งานแผนพลังงาน '{plan.Name}' แล้ว", $"Activated power plan '{plan.Name}'"));
        return (false, string.IsNullOrWhiteSpace(stderr) ? stdout : stderr);
    }

    public (bool ok, string msg) DeletePlan(PowerPlanEntry plan)
    {
        if (plan.IsActive)
            return (false, AppSettingsService.T("ไม่สามารถลบแผนพลังงานที่กำลังใช้งานอยู่ได้", "Cannot delete the currently active power plan"));
        if (BuiltInGuids.Contains(plan.Guid))
            return (false, AppSettingsService.T("ไม่สามารถลบแผนพลังงานมาตรฐานของ Windows ได้", "Cannot delete built-in Windows power plans"));

        var (code, stdout, stderr) = RunPowerCfg($"/delete {plan.Guid}");
        if (code == 0)
            return (true, AppSettingsService.T($"ลบแผนพลังงาน '{plan.Name}' แล้ว", $"Deleted power plan '{plan.Name}'"));
        return (false, string.IsNullOrWhiteSpace(stderr) ? stdout : stderr);
    }

    public static bool IsBuiltIn(string guid) => BuiltInGuids.Contains(guid);

    private static (int code, string stdout, string stderr) RunPowerCfg(string args)
    {
        var psi = new ProcessStartInfo("powercfg.exe", args)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        using var p = Process.Start(psi);
        if (p == null) return (-1, "", "Cannot start powercfg.exe");
        string stdout = p.StandardOutput.ReadToEnd();
        string stderr = p.StandardError.ReadToEnd();
        p.WaitForExit(10000);
        return (p.ExitCode, stdout.Trim(), stderr.Trim());
    }
}
